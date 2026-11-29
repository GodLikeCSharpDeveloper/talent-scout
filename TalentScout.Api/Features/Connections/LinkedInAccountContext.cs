using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Connections;

public sealed class LinkedInAccountContext(ICurrentUser currentUser, IIntegrationConnectionRepository connections) : ILinkedInAccount
{
    private string? accountId;
    private Guid? ownerId;

    public async Task<string> GetIdAsync(CancellationToken ct)
    {
        if (accountId is not null)
            return accountId;

        var owner = ownerId ?? (currentUser.IsAuthenticated ? currentUser.Id : null);

        if (owner is null)
            throw new ApiException(409, "Choose a LinkedIn account for this operation.");

        var connected = await connections.GetConnectedAsync(IntegrationProvider.LinkedIn, null, ct, owner);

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
        ownerId = campaign.OwnerId;
        if (campaign.LinkedInConnectionId is { } id)
        {
            var connection = await connections.FindAsync(id, ct, campaign.OwnerId);

            if (connection is null || connection.Provider != IntegrationProvider.LinkedIn || connection.Status != IntegrationStatus.Connected)
                throw new ApiException(409, "Reconnect the campaign's LinkedIn account in settings.");

            accountId = connection.ExternalId;
        }
        else
        {
            accountId = await GetIdAsync(ct);
            campaign.LinkedInConnectionId = (await connections.FindByExternalIdAsync(IntegrationProvider.LinkedIn, accountId, ct, campaign.OwnerId))!.Id;
        }
    }

    public async Task SelectExternalAsync(string externalId, CancellationToken ct)
    {
        var connection = await connections.FindByExternalIdAsync(
            IntegrationProvider.LinkedIn,
            externalId,
            ct,
            currentUser.IsAuthenticated ? currentUser.Id : null);

        if (connection is null)
            throw new ApiException(403, "Unknown LinkedIn connection.");

        accountId = externalId;
        ownerId = connection.OwnerId;
    }
}