using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Administration.Handlers;

public sealed class GetAdminUserHandler(IAdministrationRepository administration, IIntegrationConnectionRepository connections)
{
    private const int ActivityLimit = 30;

    public async Task<Result<AdminUserDetail>> HandleAsync(Guid id, CancellationToken ct)
    {
        var user = await administration.GetUserSummaryAsync(id, DateTimeOffset.UtcNow, ct);
        if (user is null)
            return Result<AdminUserDetail>.NotFound("User was not found.");

        var accounts = (await connections.ListAsync(ct, id)).Select(row => new AdminConnectionView(
            row.Connection.Id,
            row.Connection.Provider,
            row.Connection.ExternalId,
            row.Connection.Name,
            row.Connection.Status,
            row.Connection.LastError,
            row.Connection.CreatedAt,
            row.Restriction)).ToList();

        return Result<AdminUserDetail>.Success(
            new AdminUserDetail(
                user,
                accounts,
                await administration.GetCampaignsAsync(id, ct),
                await administration.GetActivityAsync(id, ActivityLimit, ct),
                await administration.GetActionsAsync(id, 0, ActivityLimit, ct)));
    }
}