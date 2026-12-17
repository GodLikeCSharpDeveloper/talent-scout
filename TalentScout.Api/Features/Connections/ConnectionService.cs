using Microsoft.AspNetCore.WebUtilities;
using TalentScout.Api.Infrastructure.Http;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.Scheduling.Calendly;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Connections;

public sealed class ConnectionService(
    IUnitOfWork unitOfWork,
    IOptions<PublicApiOptions> options,
    IOptions<UnipileLinkedInOptions> linkedIn,
    IOptions<CalendlyOptions> scheduling,
    ILinkedInAccountAuthentication linkedInAuth,
    ILogger<ConnectionService> logger,
    ConnectionStore store,
    CalendlyConnectionFlow calendlyFlow)
{
    private const string ReturnPath = "/connections-complete";

    private string BaseUrl => options.Value.BaseUrl.TrimEnd('/');
    private bool PublicUrlConfigured => Uri.TryCreate(options.Value.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == "https";
    private bool LinkedInAvailable => PublicUrlConfigured && linkedIn.Value.IsConfigured;

    private bool CalendlyAvailable => PublicUrlConfigured && scheduling.Value.IsConfigured;

    public async Task<ConnectionsResponse> ListAsync(CancellationToken ct)
    {
        return new ConnectionsResponse(LinkedInAvailable, CalendlyAvailable, await store.ListAsync(ct));
    }

    public async Task<ConnectionStart> ConnectAsync(string provider, ConnectRequest request, CancellationToken ct)
    {
        if (!Enum.TryParse<IntegrationProvider>(provider, true, out var kind) || !Enum.IsDefined(kind))
            throw new ApiException(400, "Invalid provider connection request.");

        EnsureAvailable(kind);
        var pending = await store.CreateLoginAsync(kind, request, ct);
        var url = kind == IntegrationProvider.LinkedIn
            ? await UnipileLoginUrlAsync(pending.State, pending.Verifier, pending.ExpiresAt, pending.ReconnectAccountId, ct)
            : calendlyFlow.AuthorizationUrl(pending.State, pending.Verifier);

        return new ConnectionStart(url, pending.State);
    }

    public async Task CompleteLinkedInAsync(string ticket, string? key, HostedAuthNotification notification, CancellationToken ct)
    {
        var login = await store.FindLoginAsync(ticket, IntegrationProvider.LinkedIn, ct);

        if (notification.Name != ticket || !store.VerifierMatches(login, key))
            throw new ApiException(401, "Invalid connection callback.");

        if (login.ConsumedAt is not null)
            return;

        if (notification.Status is not ("CREATION_SUCCESS" or "RECONNECTED"))
            throw new ApiException(400, "Invalid provider connection request.");
        if (string.IsNullOrWhiteSpace(notification.AccountId) || notification.AccountId.Length > 100)
            throw new ApiException(400, "Invalid provider connection request.");

        var account = await linkedInAuth.GetAccountAsync(notification.AccountId, ct);

        if (account.Id != notification.AccountId || account.Type != "LINKEDIN")
            throw new ApiException(400, "Invalid provider connection request.");

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        if (!await store.ConsumeAsync(login, ct))
            return;

        try
        {
            var connection = await store.FindConnectionAsync(login, account.Id, ct);
            connection.Name = account.Name ?? "LinkedIn";
            MarkConnected(connection);
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (ApiException exception) when (exception.Status == 409)
        {
            logger.LogFailure(exception, "Connect LinkedIn account", login.ReconnectId, ct);
            await transaction.RollbackAsync(CancellationToken.None);
            unitOfWork.Clear();
            await store.RecordFailureAsync(login, exception.Message);
        }
    }

    public async Task<ConnectionCompletion> CompleteCalendlyAsync(string state, string? code, string? error, CancellationToken ct)
    {
        var login = await store.FindLoginAsync(state, IntegrationProvider.Calendly, ct);

        if (login.ConsumedAt is not null || !await store.ConsumeAsync(login, ct))
            throw new ApiException(409, "This connection link was already used.");

        if (error is not null || string.IsNullOrWhiteSpace(code))
            return Finish(login, state, true);

        try
        {
            await calendlyFlow.ConnectAsync(login, code, ct);

            return Finish(login, state, false);
        }
        catch (Exception exception) when (login.ReturnUrl is not null && !ct.IsCancellationRequested)
        {
            var reason = exception is ApiException ? exception.Message : "Calendly connection could not be completed.";
            logger.LogFailure(exception, "Connect Calendly account", login.ReconnectId, ct);

            return Finish(login, state, true, reason);
        }
    }

    public Task DisconnectAsync(Guid id, CancellationToken ct)
    {
        return store.DisconnectAsync(id, ct);
    }

    public async Task<ConnectionCompletion> CompletionAsync(bool failed = false, string? ticket = null, CancellationToken ct = default)
    {
        if (ticket is null)
            return new ConnectionCompletion(Text: "Return to TalentScout to connect an account.");

        var login = await store.FindLoginAsync(ticket, IntegrationProvider.LinkedIn, ct);

        if (!failed && login.ConsumedAt is null)
            return new ConnectionCompletion(Text: "Finishing account connection…", Pending: true);

        return Finish(login, ticket, failed || login.FailureReason is not null, login.FailureReason);
    }

    private void EnsureAvailable(IntegrationProvider kind)
    {
        if (!PublicUrlConfigured)
            throw new ApiException(503, "Configure the public API URL on the server before connecting accounts.");
        if (kind == IntegrationProvider.LinkedIn && !LinkedInAvailable)
            throw new ApiException(503, "Configure Unipile on the server.");
        if (kind == IntegrationProvider.Calendly && !CalendlyAvailable)
            throw new ApiException(503, "Configure the Calendly OAuth application on the server.");
    }

    private Task<string> UnipileLoginUrlAsync(string state, string key, DateTimeOffset expiresAt, string? reconnectAccountId, CancellationToken ct)
    {
        return linkedInAuth.GetLoginUrlAsync(
            new LinkedInLogin(
                state,
                expiresAt,
                options.Value.Callback("unipile") + "?ticket=" + state + "&key=" + key,
                BaseUrl + "/api/connections/complete?ticket=" + state,
                BaseUrl + "/api/connections/complete?failed=true&ticket=" + state,
                reconnectAccountId),
            ct);
    }

    private static void MarkConnected(IntegrationConnection connection)
    {
        connection.Status = IntegrationStatus.Connected;
        connection.LastError = null;
    }

    private static ConnectionCompletion Finish(IntegrationLogin login, string state, bool failed, string? reason = null)
    {
        if (login.ReturnUrl is null)
            return new ConnectionCompletion(Text: failed ? "Connection was not completed. Return to TalentScout and try again." : "Connection completed. You can close this tab and return to TalentScout.");

        ExtensionReturnUrl.Validate(login.ReturnUrl, ReturnPath);

        return new ConnectionCompletion(
            QueryHelpers.AddQueryString(
                login.ReturnUrl,
                new Dictionary<string, string?>
                    { ["state"] = state, ["status"] = failed ? "error" : "connected", ["message"] = failed ? reason : null }));
    }
}