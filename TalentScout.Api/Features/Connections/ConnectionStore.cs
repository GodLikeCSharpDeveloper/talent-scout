using Microsoft.AspNetCore.DataProtection;
using TalentScout.Data.Repositories;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Features.Connections;
public sealed class ConnectionStore(IIntegrationConnectionRepository connections, IUnitOfWork unitOfWork, WorkspaceScope workspace, IDataProtectionProvider protection)
{
    private IDataProtector Protector => protection.CreateProtector("TalentScout.IntegrationLogin.v1");

    public async Task<List<ConnectionView>> ListAsync(CancellationToken ct)
    {
        return (await connections.ListAsync(ct)).Select(row =>
        {
            var connection = row.Connection;
            return new ConnectionView(connection.Id, connection.Provider, connection.ExternalId, connection.Name, connection.Status,
                connection.LastError, connection.SchedulingUrl, connection.CreatedAt, row.Restriction);
        }).ToList();
    }

    public async Task<PendingConnection> CreateLoginAsync(IntegrationProvider kind, ConnectRequest request, CancellationToken ct)
    {
        if (request.ReturnUrl is not null) ExtensionReturnUrl.Validate(request.ReturnUrl, "/connections-complete");
        IntegrationConnection? reconnect = null;
        if (request.ReconnectId is { } id)
        {
            reconnect = await connections.FindAsync(id, ct);
            if (reconnect is null || reconnect.Provider != kind)
                throw new ApiException(404, "Connection was not found.");
        }
        var state = Secrets.NewToken();
        var verifier = Secrets.NewToken(48);
        var login = new IntegrationLogin
        {
            StateHash = Secrets.Hash(state), Provider = kind, ReturnUrl = request.ReturnUrl, ReconnectId = reconnect?.Id,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(15),
            ProtectedVerifier = kind == IntegrationProvider.Calendly ? Protector.Protect(verifier) : null
        };
        await connections.DeleteExpiredLoginsAsync(DateTimeOffset.UtcNow.AddDays(-1), ct);
        connections.AddLogin(login);
        await unitOfWork.SaveChangesAsync(ct);
        return new PendingConnection(state, verifier, login.ExpiresAt, reconnect?.ExternalId);
    }

    public string Verifier(IntegrationLogin login) => Protector.Unprotect(login.ProtectedVerifier!);

    public async Task DisconnectAsync(Guid id, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await connections.LockAsync(id, ct);
        var connection = await connections.FindAsync(id, ct)
            ?? throw new ApiException(404, "Connection was not found.");
        connection.Status = IntegrationStatus.Disconnected;
        connection.ProtectedAccessToken = null;
        connection.ProtectedRefreshToken = null;
        connection.TokenExpiresAt = null;
        connection.LastError = null;
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IntegrationLogin> FindLoginAsync(string state, IntegrationProvider provider, CancellationToken ct)
    {
        if (state.Length is < 32 or > 128)
            throw new ApiException(401, "Invalid connection ticket.");

        var stateHash = Secrets.Hash(state);
        var login = await connections.FindLoginAsync(stateHash, provider, ct)
                    ?? throw new ApiException(401, "Invalid or expired connection ticket. Start again from settings.");
        workspace.ForUser(login.OwnerId);

        return login;
    }

    public async Task<bool> ConsumeAsync(IntegrationLogin login, CancellationToken ct)
    {
        return await connections.ConsumeLoginAsync(login.StateHash, ct);
    }

    public Task RecordFailureAsync(IntegrationLogin login, string reason)
    {
        return connections.RecordLoginFailureAsync(login.StateHash, reason, CancellationToken.None);
    }

    public async Task<IntegrationConnection> FindConnectionAsync(IntegrationLogin login, string externalId, CancellationToken ct)
    {
        if (await connections.BelongsToAnotherOwnerAsync(login.Provider, externalId, login.OwnerId, ct))
            throw new ApiException(409, "This provider account is connected to another TalentScout workspace.");

        if (login.ReconnectId is { } id)
        {
            var existing = await connections.FindAsync(id, ct) ?? throw new ApiException(404, "Connection was not found.");

            return existing.ExternalId == externalId ? existing : throw new ApiException(409, "Reconnect using the original account.");
        }

        var connection = await connections.FindByExternalIdAsync(login.Provider, externalId, ct);

        if (connection is not null)
            return connection;

        connection = new IntegrationConnection { Provider = login.Provider, ExternalId = externalId };
        connections.Add(connection);

        return connection;
    }

}

public sealed record PendingConnection(string State, string Verifier, DateTimeOffset ExpiresAt, string? ReconnectAccountId);
