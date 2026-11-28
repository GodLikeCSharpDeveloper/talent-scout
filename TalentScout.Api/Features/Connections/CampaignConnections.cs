using TalentScout.Data.Repositories;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Features.Connections;

public sealed class CampaignConnections(IIntegrationConnectionRepository connections)
{
    public async Task AssignAsync(Campaign campaign, Guid? linkedIn, Guid? calendly, CancellationToken ct)
    {
        linkedIn = await ResolveAsync(linkedIn ?? campaign.LinkedInConnectionId, IntegrationProvider.LinkedIn, ct);
        calendly = await ResolveAsync(calendly ?? campaign.CalendlyConnectionId, IntegrationProvider.Calendly, ct);
        if (linkedIn != campaign.LinkedInConnectionId && linkedIn is { } id)
        {
            var external = (await connections.FindAsync(id, ct))!.ExternalId;

            if (await connections.HasOtherSenderAsync(campaign.Id, external, ct))
                throw new ApiException(409, "This campaign already has conversations on another LinkedIn account. Create a new campaign to use a different sender.");
        }

        if (calendly != campaign.CalendlyConnectionId && campaign.CalendlyConnectionId is not null &&
            await connections.HasBookingLinksAsync(campaign.Id, ct))
            throw new ApiException(409, "A booking link has already been prepared with this Calendly account.");

        campaign.LinkedInConnectionId = linkedIn;
        campaign.CalendlyConnectionId = calendly;
    }

    private async Task<Guid?> ResolveAsync(Guid? id, IntegrationProvider provider, CancellationToken ct)
    {
        var connected = await connections.GetConnectedAsync(provider, id, ct);
        if (id is not null)
        {
            if (connected.Count == 0)
                throw new ApiException(409, "Choose a connected account of the correct provider.");

            return id;
        }

        var ids = connected.Select(x => x.Id).ToList();

        return ids.Count == 1 ? ids[0] : null;
    }
}