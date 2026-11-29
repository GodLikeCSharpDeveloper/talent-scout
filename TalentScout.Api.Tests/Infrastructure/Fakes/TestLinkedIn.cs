using System.Collections.Concurrent;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Shared;

namespace TalentScout.Api.Tests.Infrastructure.Fakes;

public sealed class TestLinkedIn : ILinkedInGateway, ILinkedInProfiles, ILinkedInContacts, ILinkedInConversations, ILinkedInSearchParameters, ILinkedInSynchronization
{
    private readonly ConcurrentDictionary<string, CandidateProfile> profiles = new();
    public LinkedInSyncSnapshot? SyncSnapshot { get; set; }
    public bool FailSynchronization { get; set; }
    public List<OutgoingMessage> Sent { get; } = [];
    public Queue<TestProfileSearchPage> SearchPages { get; } = new();
    public List<ProfileSearch> Searches { get; } = [];
    public List<string> LocationQueries { get; } = [];
    public bool FailAfterSend { get; set; }
    public LinkedInContactStatus ContactStatus { get; set; } = new(true, true, false);
    public List<(string RecipientId, string? Note)> Invitations { get; } = [];
    public bool FailAfterInvitation { get; set; }
    public LinkedInChat? Chat { get; set; }

    public Task<LinkedInContactStatus> GetStatusAsync(string recipientId, CancellationToken ct)
    {
        return Task.FromResult(ContactStatus);
    }

    public Task<string> SendInvitationAsync(string recipientId, string? note, CancellationToken ct)
    {
        lock (Invitations)
            Invitations.Add((recipientId, note));

        if (FailAfterInvitation)
            throw new TimeoutException("Invitation accepted but response lost.");

        return Task.FromResult(Guid.NewGuid().ToString());
    }

    public Task<LinkedInChat> GetChatAsync(string chatId, CancellationToken ct)
    {
        if (Chat is not null)
            return Task.FromResult(Chat);

        throw new NotSupportedException("This fake does not model chat metadata.");
    }

    public Task<ProfileSearchResult> SearchAsync(ProfileSearch search, CancellationToken ct)
    {
        Searches.Add(search);

        var page = SearchPages.Count > 0 ? SearchPages.Dequeue() : new TestProfileSearchPage([], null);
        foreach (var profile in page.Profiles)
            profiles[profile.ExternalId] = profile;

        return Task.FromResult(new ProfileSearchResult(page.Profiles.Select(x => new LinkedInProfileReference(x.ExternalId)).ToList(), page.NextCursor));
    }

    public Task<SentMessage> SendAsync(OutgoingMessage message, CancellationToken ct)
    {
        lock (Sent)
            Sent.Add(message);

        if (FailAfterSend)
            throw new TimeoutException("Simulated provider timeout after accepting the message.");

        return Task.FromResult(new SentMessage(Guid.NewGuid().ToString(), message.ChatId ?? Guid.NewGuid().ToString()));
    }

    public Task<CandidateProfile> GetProfileAsync(string identifier, CancellationToken ct)
    {
        return Task.FromResult(profiles[identifier]);
    }

    public Task<IReadOnlyList<LinkedInSearchLocation>> FindLocationsAsync(string query, CancellationToken ct)
    {
        LocationQueries.Add(query);

        return Task.FromResult<IReadOnlyList<LinkedInSearchLocation>>([new LinkedInSearchLocation("test-location", query)]);
    }

    public Task<LinkedInSyncSnapshot> ReadAsync(string recipientId, string? chatId, CancellationToken ct)
    {
        if (FailSynchronization)
            throw new ApiException(503, "Provider unavailable.");

        return Task.FromResult(SyncSnapshot ?? new LinkedInSyncSnapshot(ContactStatus, Chat, []));
    }
}