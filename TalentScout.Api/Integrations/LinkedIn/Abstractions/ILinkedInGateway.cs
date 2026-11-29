using TalentScout.Api.Integrations.LinkedIn.Models;

namespace TalentScout.Api.Integrations.LinkedIn.Abstractions;

public interface ILinkedInGateway
{
    Task<ProfileSearchResult> SearchAsync(ProfileSearch search, CancellationToken ct);
    Task<SentMessage> SendAsync(OutgoingMessage message, CancellationToken ct);
}