using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;
using TalentScout.Data.ReadModels;

namespace TalentScout.Api.Features.Administration.Handlers;

public sealed class GetAdminUsersHandler(IAdministrationRepository administration)
{
    public async Task<Result<List<AdminUserRecord>>> HandleAsync(CancellationToken ct)
    {
        return Result<List<AdminUserRecord>>.Success(await administration.GetUsersAsync(DateTimeOffset.UtcNow, ct));
    }
}