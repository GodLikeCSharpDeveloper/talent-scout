using TalentScout.Data.Repositories;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Features.Connections;
public sealed class LinkedInAccountContext(IIntegrationConnectionRepository connections) : ILinkedInAccount
{
    private string? accountId;

    public async Task<string> GetIdAsync(CancellationToken ct)
    {
        if (accountId is not null)
            return accountId;

        var connected = await connections.GetConnectedAsync(IntegrationProvider.LinkedIn, null, ct);

        return accountId = connected.Count == 1
            ? connected[0].ExternalId
            : throw new ApiException(
                409,
                connected.Count == 0
                    ? "Connect a LinkedIn account in settings."
                    : "Choose a LinkedIn account for this campaign.");
    }

    public async Task SelectCampaignAsync(Campaign campaign, CancellationToken ct)
    {
        if (campaign.LinkedInConnectionId is { } id)
        {
            var connection = await connections.FindAsync(id, ct);

            if (connection is null || connection.Provider != IntegrationProvider.LinkedIn || connection.Status != IntegrationStatus.Connected)
                throw new ApiException(409, "Reconnect the campaign's LinkedIn account in settings.");

            accountId = connection.ExternalId;
        }
        else
        {
            accountId = await GetIdAsync(ct);
            campaign.LinkedInConnectionId = (await connections.FindByExternalIdAsync(IntegrationProvider.LinkedIn, accountId, ct))!.Id;
        }
    }

    public async Task SelectExternalAsync(string externalId, CancellationToken ct)
    {
        if (await connections.FindByExternalIdAsync(IntegrationProvider.LinkedIn, externalId, ct) is null)
            throw new ApiException(403, "Unknown LinkedIn connection.");

        accountId = externalId;
    }
}