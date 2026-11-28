using Microsoft.AspNetCore.WebUtilities;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Api.Integrations.Scheduling;
using TalentScout.Api.Integrations.Scheduling.Calendly;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Connections;
public sealed class CalendlyConnectionFlow(IUnitOfWork unitOfWork, ConnectionStore store, CalendlySession session,
    IOptions<ConnectionOptions> options, IOptions<SchedulingOptions> scheduling, CalendlyOAuthApi oauth, ICalendlyApi calendly)
{
    public string AuthorizationUrl(string state, string verifier)
    {
        return QueryHelpers.AddQueryString(
            "https://auth.calendly.com/oauth/authorize",
            new Dictionary<string, string?>
            {
                ["client_id"] = options.Value.CalendlyClientId, ["response_type"] = "code", ["redirect_uri"] = options.Value.Callback("calendly"),
                ["state"] = state, ["code_challenge_method"] = "S256", ["code_challenge"] = Secrets.PkceChallenge(verifier),
                ["scope"] = options.Value.CalendlyScopes
            });
    }

    public async Task ConnectAsync(IntegrationLogin login, string code, CancellationToken ct)
    {
        var tokens = await oauth.ExchangeAsync(code, store.Verifier(login), ct);
        var user = await calendly.GetCurrentUserAsync(tokens.AccessToken, ct);
        var connection = await store.FindConnectionAsync(login, user.Uri, ct);
        connection.Name = user.Name ?? "Calendly";
        connection.SchedulingUrl = user.SchedulingUrl;
        connection.ProtectedAccessToken = session.Protect(tokens.AccessToken);
        connection.ProtectedRefreshToken = session.Protect(tokens.RefreshToken);
        connection.TokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(tokens.ExpiresIn);
        connection.Status = IntegrationStatus.Connected;
        connection.LastError = null;
        await unitOfWork.SaveChangesAsync(ct);
        session.ConnectionId = connection.Id;
        try
        {
            await calendly.EnsureWebhookAsync(scheduling.Value.WebhookUrl, scheduling.Value.WebhookSigningKey, ct);
        }
        catch (Exception exception)
        {
            connection.Status = IntegrationStatus.WebhookError;
            connection.LastError = exception is ApiException ? exception.Message : "Calendly webhook registration failed.";
            await unitOfWork.SaveChangesAsync(CancellationToken.None);

            throw;
        }
    }
}
