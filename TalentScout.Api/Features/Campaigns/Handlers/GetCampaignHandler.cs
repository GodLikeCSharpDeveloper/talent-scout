using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Campaigns.Handlers;

public sealed class GetCampaignHandler(ICurrentUser currentUser, ICampaignRepository campaigns)
{
    public async Task<Result<Campaign>> HandleAsync(Guid id, CancellationToken ct)
    {
        var campaign = await campaigns.FindAsync(id, ct, currentUser.Id);

        return campaign is null
            ? Result<Campaign>.NotFound("Campaign was not found.")
            : Result<Campaign>.Success(campaign);
    }
}