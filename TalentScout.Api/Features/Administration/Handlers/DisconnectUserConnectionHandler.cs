using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Administration.Handlers;

public sealed class DisconnectUserConnectionHandler(
    ICurrentUser currentUser,
    IIntegrationConnectionRepository connections,
    IAdministrationRepository administration,
    IUnitOfWork unitOfWork)
{
    public async Task<Result> HandleAsync(Guid id, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await connections.LockAsync(id, ct);
        var connection = await connections.FindAsync(id, ct);
        if (connection is null)
            return Result.NotFound("Connection was not found.");
        if (connection.Status == IntegrationStatus.Disconnected)
            return Result.Success();

        connection.Status = IntegrationStatus.Disconnected;
        connection.ProtectedAccessToken = null;
        connection.ProtectedRefreshToken = null;
        connection.TokenExpiresAt = null;
        connection.LastError = null;
        administration.Add(
            new AdminAction
            {
                ActorId = currentUser.Id, TargetUserId = connection.OwnerId, Action = AdminActions.ConnectionDisconnected,
                Details = $"{connection.Provider}: {connection.Name}"
            });
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Result.Success();
    }
}