using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Infrastructure.Fakes;

public sealed class TestAccountContext(string id) : ILinkedInAccount
{
    public Task<string> GetIdAsync(CancellationToken ct)
    {
        return Task.FromResult(id);
    }

    public Task SelectCampaignAsync(Campaign campaign, CancellationToken ct)
    {
        return Task.CompletedTask;
    }

    public Task SelectExternalAsync(string externalId, CancellationToken ct)
    {
        return Task.CompletedTask;
    }
}