using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;

namespace TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;

public sealed class UnipileContactsAdapter(ILinkedInAccount accounts, IUnipileProfilesApi profiles, IOptions<UnipileLinkedInOptions> options) : ILinkedInContacts
{
    public async Task<LinkedInContactStatus> GetStatusAsync(string recipientId, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(await accounts.GetIdAsync(ct), recipientId, ct);
        var connected = profile.IsRelationship || profile.NetworkDistance == "FIRST_DEGREE";
        var invitationStatus = profile.Invitation switch
        {
            { Type: "SENT", Status: "PENDING" } => ConnectionInvitationStatus.Pending,
            { Type: "SENT", Status: "IGNORED" } => ConnectionInvitationStatus.Declined,
            { Type: "SENT", Status: "WITHDRAWN" } => ConnectionInvitationStatus.Withdrawn,
            _ => (ConnectionInvitationStatus?)null
        };

        return new LinkedInContactStatus(
            connected || options.Value.UseInMail,
            connected,
            invitationStatus == ConnectionInvitationStatus.Pending,
            SentInvitationStatus: invitationStatus);
    }

    public async Task<string> SendInvitationAsync(string recipientId, string? note, CancellationToken ct)
    {
        var invitation = await profiles.InviteAsync(await accounts.GetIdAsync(ct), recipientId, note, ct);

        return !string.IsNullOrWhiteSpace(invitation.InvitationId)
            ? invitation.InvitationId
            : throw new ApiException(502, "Unipile did not confirm the connection invitation.");
    }
}