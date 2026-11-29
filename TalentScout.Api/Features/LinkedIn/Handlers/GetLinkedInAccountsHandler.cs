using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.LinkedIn.Handlers;

public sealed class GetLinkedInAccountsHandler(ICurrentUser currentUser, IIntegrationConnectionRepository connections)
{
    public async Task<Result<IReadOnlyList<LinkedInAccount>>> HandleAsync(CancellationToken ct)
    {
        var rows = await connections.ListAsync(ct, currentUser.Id);
        IReadOnlyList<LinkedInAccount> accounts = rows.Where(row => row.Connection.Provider == IntegrationProvider.LinkedIn)
            .Select(row => new LinkedInAccount(row.Connection.ExternalId, row.Connection.Name, "LINKEDIN")).ToList();

        return Result<IReadOnlyList<LinkedInAccount>>.Success(accounts);
    }
}