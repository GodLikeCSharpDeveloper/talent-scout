using Microsoft.AspNetCore.DataProtection;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Connections;

public sealed class ConnectionStore(ICurrentUser currentUser, IIntegrationConnectionRepository connections, IUnitOfWork unitOfWork, IDataProtectionProvider protection)
{
    private const string AlreadyConnectedMessage = "This service is already connected. Disconnect the current account before connecting another one.";

    private IDataProtector Protector => protection.CreateProtector("TalentScout.IntegrationLogin.v1");

    public async Task<List<ConnectionView>> ListAsync(CancellationToken ct)
    {
        return (await connections.ListAsync(ct, currentUser.Id)).Select(row =>
        {
            var connection = row.Connection;

            return new ConnectionView(
                connection.Id,
                connection.Provider,
                connection.ExternalId,
                connection.Name,
                connection.Status,
                connection.LastError,
                connection.SchedulingUrl,
                connection.CreatedAt,
                row.Restriction);
        }).ToList();
    }

    public async Task<PendingConnection> CreateLoginAsync(IntegrationProvider kind, ConnectRequest request, CancellationToken ct)
    {
        if (request.ReturnUrl is not null)
            ExtensionReturnUrl.Validate(request.ReturnUrl, "/connections-complete");
        IntegrationConnection? reconnect = null;
        if (request.ReconnectId is { } id)
        {
            reconnect = await connections.FindAsync(id, ct, currentUser.Id);

            if (reconnect is null || reconnect.Provider != kind)
                throw new ApiException(404, "Connection was not found.");
        }

        if (reconnect?.Status == IntegrationStatus.Connected)
            throw new ApiException(409, "This account is already connected.");
        if (await connections.HasActiveAsync(kind, reconnect?.Id, ct, currentUser.Id))
            throw new ApiException(409, AlreadyConnectedMessage);

        var state = Secrets.NewToken();
        var verifier = Secrets.NewToken(48);
        var login = new IntegrationLogin
        {
            OwnerId = currentUser.Id,
            StateHash = Secrets.Hash(state), Provider = kind, ReturnUrl = request.ReturnUrl, ReconnectId = reconnect?.Id,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(15),
            ProtectedVerifier = Protector.Protect(verifier)
        };
        await connections.DeleteExpiredLoginsAsync(DateTimeOffset.UtcNow.AddDays(-1), ct);
        connections.AddLogin(login);
        await unitOfWork.SaveChangesAsync(ct);

        return new PendingConnection(state, verifier, login.ExpiresAt, reconnect?.ExternalId);
    }

    public string Verifier(IntegrationLogin login)
    {
        return Protector.Unprotect(login.ProtectedVerifier!);
    }

    public bool VerifierMatches(IntegrationLogin login, string? supplied)
    {
        return supplied is not null && login.ProtectedVerifier is not null && Secrets.Matches(supplied, Verifier(login));
    }

    public async Task DisconnectAsync(Guid id, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await connections.LockAsync(id, ct);
        var connection = await connections.FindAsync(id, ct, currentUser.Id)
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

        await connections.LockAsync(login.OwnerId, ct);
        IntegrationConnection? connection;
        if (login.ReconnectId is { } id)
        {
            var existing = await connections.FindAsync(id, ct, login.OwnerId) ?? throw new ApiException(404, "Connection was not found.");

            connection = existing.ExternalId == externalId ? existing : throw new ApiException(409, "Reconnect using the original account.");
        }
        else
            connection = await connections.FindByExternalIdAsync(login.Provider, externalId, ct, login.OwnerId);

        if (await connections.HasActiveAsync(login.Provider, connection?.Id, ct, login.OwnerId))
            throw new ApiException(409, AlreadyConnectedMessage);

        if (connection is not null)
            return connection;

        connection = new IntegrationConnection { OwnerId = login.OwnerId, Provider = login.Provider, ExternalId = externalId };
        connections.Add(connection);

        return connection;
    }
}

public sealed record PendingConnection(string State, string Verifier, DateTimeOffset ExpiresAt, string? ReconnectAccountId);