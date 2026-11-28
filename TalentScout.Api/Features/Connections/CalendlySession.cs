using Microsoft.AspNetCore.DataProtection;
using TalentScout.Data.Repositories;
using TalentScout.Api.Integrations.Scheduling.Calendly;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Features.Connections;

public sealed class CalendlySession(IServiceScopeFactory scopes, IDataProtectionProvider protection, WorkspaceScope workspace) : ICalendlyAccessTokenProvider
{
    public Guid? ConnectionId { get; set; }
    private IDataProtector Protector => protection.CreateProtector("TalentScout.IntegrationTokens.v1");

    public async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        var connection = await GetConnectionAsync(ct);

        if (connection.TokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
            return Protector.Unprotect(connection.ProtectedAccessToken!);
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<WorkspaceScope>().CopyFrom(workspace);
        var connections = scope.ServiceProvider.GetRequiredService<IIntegrationConnectionRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await connections.LockAsync(connection.Id, ct);
        connection = await connections.FindAsync(connection.Id, ct) ?? throw new ApiException(409, "Reconnect the Calendly account in settings.");

        if (connection.Status != IntegrationStatus.Connected)
            throw new ApiException(409, "Reconnect the Calendly account in settings.");

        if (connection.TokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
            return Protector.Unprotect(connection.ProtectedAccessToken!);

        try
        {
            var tokens = await scope.ServiceProvider.GetRequiredService<CalendlyOAuthApi>().RefreshAsync(Protector.Unprotect(connection.ProtectedRefreshToken!), ct);
            connection.ProtectedAccessToken = Protect(tokens.AccessToken);
            connection.ProtectedRefreshToken = Protect(tokens.RefreshToken);
            connection.TokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(tokens.ExpiresIn);
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return tokens.AccessToken;
        }
        catch
        {
            connection.Status = IntegrationStatus.NeedsReconnect;
            connection.ProtectedAccessToken = connection.ProtectedRefreshToken = null;
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);

            throw;
        }
    }

    public string Protect(string value)
    {
        return Protector.Protect(value);
    }

    public async Task<IntegrationConnection> GetConnectionAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<WorkspaceScope>().CopyFrom(workspace);
        var connections = scope.ServiceProvider.GetRequiredService<IIntegrationConnectionRepository>();
        var connected = await connections.GetConnectedAsync(IntegrationProvider.Calendly, ConnectionId, ct);

        if (connected.Count != 1)
            throw new ApiException(409, "Choose a connected Calendly account for this campaign.");

        ConnectionId = connected[0].Id;

        return connected[0];
    }
}