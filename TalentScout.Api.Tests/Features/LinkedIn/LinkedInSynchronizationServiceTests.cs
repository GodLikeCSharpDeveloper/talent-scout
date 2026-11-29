using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Tests.Features.LinkedIn;

public sealed class LinkedInSynchronizationServiceTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData(ConnectionInvitationStatus.Declined, "Declined")]
    [InlineData(ConnectionInvitationStatus.Withdrawn, "Withdrawn")]
    [InlineData(null, "Inactive")]
    public async Task Missing_sent_invitation_sets_the_reported_connection_state(ConnectionInvitationStatus? providerStatus, string expectedState)
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await AdvanceAsync(app, enrollment);

        // Act
        var synchronized = await app.SynchronizeInvitationStatusAsync(client, enrollment, providerStatus);

        // Assert
        Assert.Equal(expectedState, synchronized["connectionState"]!.ToString());
    }

    [Fact]
    public async Task Synchronization_inserts_missing_ids_once_without_overwriting_messages_or_campaign_stage()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        var now = DateTimeOffset.UtcNow.AddSeconds(1);
        var outgoing = new LinkedInSyncMessage("manual-out", "I sent this in LinkedIn", now, true);
        var incoming = new LinkedInSyncMessage("manual-in", "Yes, interested", now.AddSeconds(1), false);
        var snapshot = new LinkedInSyncSnapshot(
            new LinkedInContactStatus(true, true, false),
            new LinkedInChat(TestConstants.LinkedInAccountId, "manual-chat", "provider-chat", null),
            [outgoing, incoming, incoming]);

        // Act
        app.LinkedIn.SyncSnapshot = snapshot;
        await client.SynchronizeAsync(enrollment);
        app.LinkedIn.SyncSnapshot = snapshot with { Messages = [outgoing with { IsDeleted = true }, incoming with { Text = "Changed text", IsEdited = true }] };
        await client.SynchronizeAsync(enrollment);

        // Assert
        var rows = await InDatabaseAsync(app, db => db.Messages.Where(x => x.EnrollmentId == enrollment).ToListAsync());
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, x => x.Kind == MessageKind.Manual && x.Content == outgoing.Text && !x.IsDeleted);
        Assert.Contains(rows, x => x.Kind == MessageKind.Reply && x.Content == incoming.Text && !x.IsEdited && x.Analyzed);
        var candidate = (await InDatabaseAsync(app, db => db.Enrollments.FindAsync(enrollment).AsTask()))!;
        Assert.Equal(CandidateStatus.Screened, candidate.Status);
        Assert.False(candidate.HasSentInitialMessage);
        Assert.Empty(app.LinkedIn.Sent);
        Assert.Empty(app.LinkedIn.Invitations);
    }

    [Fact]
    public async Task Synchronization_imports_a_new_reply_for_the_reply_worker()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var enrollment = await IntroducedAsync(client);
        app.LinkedIn.SyncSnapshot = NewReplySnapshot();

        // Act
        await client.SynchronizeAsync(enrollment);

        // Assert
        Assert.Equal("AwaitingReply", await GetStatusAsync(client, enrollment));
        var replies = await InScopeAsync(app, services => services.GetRequiredService<IEnrollmentRepository>().GetPendingReplyIdsAsync(10000, CancellationToken.None));
        Assert.Contains(enrollment, replies);
    }

    [Fact]
    public async Task Imported_reply_is_analyzed_by_the_reply_pipeline()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var enrollment = await IntroducedAsync(client);
        app.LinkedIn.SyncSnapshot = NewReplySnapshot();
        await client.SynchronizeAsync(enrollment);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal("Interested", await GetStatusAsync(client, enrollment));
    }

    [Fact]
    public async Task Historical_messages_do_not_start_a_new_campaign()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client, false);
        await ScreenProfileAsync(client, enrollment);
        app.LinkedIn.SyncSnapshot = new LinkedInSyncSnapshot(
            new LinkedInContactStatus(true, true, false),
            new LinkedInChat(TestConstants.LinkedInAccountId, "old-chat", "provider-old", null),
            [
                new LinkedInSyncMessage("old-out", "Old discussion", DateTimeOffset.UtcNow.AddYears(-1), true),
                new LinkedInSyncMessage("old-in", "An old reply", DateTimeOffset.UtcNow.AddYears(-1).AddDays(1), false)
            ]);

        // Act
        await client.SynchronizeAsync(enrollment);

        // Assert
        var candidate = (await InDatabaseAsync(app, db => db.Enrollments.FindAsync(enrollment).AsTask()))!;
        Assert.False(candidate.HasSentInitialMessage);
        var replies = await InDatabaseAsync(app, db => db.Messages.Where(x => x.EnrollmentId == enrollment && x.Kind == MessageKind.Reply).ToListAsync());
        Assert.All(replies, x => Assert.True(x.Analyzed));
    }

    private static async Task<Guid> IntroducedAsync(HttpClient client)
    {
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        (await client.PostAsync($"/api/enrollments/{enrollment}/send-introduction", null)).EnsureSuccessStatusCode();

        return enrollment;
    }

    private static LinkedInSyncSnapshot NewReplySnapshot()
    {
        return new LinkedInSyncSnapshot(
            new LinkedInContactStatus(true, true, false),
            new LinkedInChat(TestConstants.LinkedInAccountId, "reply-chat-" + Guid.NewGuid(), "provider-chat", null),
            [new LinkedInSyncMessage("new-reply-" + Guid.NewGuid(), "Yes, interested", DateTimeOffset.UtcNow.AddSeconds(1), false)]);
    }
}