using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.LinkedIn.Handlers;

public sealed class RetryLinkedInOutreachHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData(ConnectionInvitationStatus.Declined)]
    [InlineData(null)]
    public async Task Declined_or_unexplained_missing_requests_cannot_be_retried(ConnectionInvitationStatus? providerStatus)
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await AdvanceAsync(app, enrollment);
        await app.SynchronizeInvitationStatusAsync(client, enrollment, providerStatus);

        // Act
        var response = await RetryAsync(client, enrollment, true);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Invitations);
    }

    [Fact]
    public async Task Withdrawn_invitation_is_resent_after_an_explicit_retry()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await AdvanceAsync(app, enrollment);
        await InDatabaseAsync(
            app,
            db => db.LinkedInConversations.Where(x => x.EnrollmentId == enrollment)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConnectionRequestedAt, DateTimeOffset.UtcNow.AddMinutes(-10))
                    .SetProperty(x => x.ConnectionRequestDelivery, DeliveryStatus.Unknown)));
        await app.SynchronizeInvitationStatusAsync(client, enrollment, ConnectionInvitationStatus.Withdrawn);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var response = await RetryAsync(client, enrollment, false);

        // Assert
        response.EnsureSuccessStatusCode();
        Assert.Equal(2, app.LinkedIn.Invitations.Count);
    }

    [Fact]
    public async Task Retry_does_not_match_unknown_delivery_by_text_or_automatically_retry_it()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await UnknownIntroductionAsync(app, client);
        app.LinkedIn.SyncSnapshot = new LinkedInSyncSnapshot(
            new LinkedInContactStatus(true, true, false),
            new LinkedInChat(TestConstants.LinkedInAccountId, "reconciled-chat-" + Guid.NewGuid(), "provider-chat", null),
            [new LinkedInSyncMessage("found-message-" + enrollment, app.LinkedIn.Sent.Single().Text, DateTimeOffset.UtcNow.AddSeconds(1), true)]);

        // Act
        var response = await RetryAsync(client, enrollment, false);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
        Assert.Equal("Screened", await GetStatusAsync(client, enrollment));
        var rows = await InDatabaseAsync(app, db => db.Messages.Where(x => x.EnrollmentId == enrollment).ToListAsync());
        Assert.Contains(rows, x => x.Kind == MessageKind.Initial && x.Delivery == DeliveryStatus.Unknown && x.ExternalId == null);
        Assert.Contains(rows, x => x.Kind == MessageKind.Manual && x.ExternalId == "found-message-" + enrollment);
    }

    [Fact]
    public async Task Unknown_delivery_requires_explicit_confirmation()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await StaleUnknownIntroductionAsync(app, client);

        // Act
        var response = await RetryAsync(client, enrollment, false);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Failed_synchronization_releases_the_lease_and_never_retries()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await StaleUnknownIntroductionAsync(app, client);
        app.LinkedIn.FailSynchronization = true;

        // Act
        var response = await RetryAsync(client, enrollment, true);

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
        var conversation = await InDatabaseAsync(app, db => db.LinkedInConversations.SingleAsync(x => x.EnrollmentId == enrollment));
        Assert.Null(conversation.SynchronizationLeaseUntil);
        Assert.NotNull(conversation.SynchronizationError);
    }

    [Fact]
    public async Task Confirmed_unknown_delivery_is_retried()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await StaleUnknownIntroductionAsync(app, client);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var response = await RetryAsync(client, enrollment, true);

        // Assert
        response.EnsureSuccessStatusCode();
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    private static Task<HttpResponseMessage> RetryAsync(HttpClient client, Guid enrollment, bool confirmNotSent)
    {
        return client.PostAsJsonAsync($"/api/enrollments/{enrollment}/linkedin/retry", new { confirmNotSent });
    }

    private static async Task<(Guid Campaign, Guid Enrollment)> UnknownIntroductionAsync(TestApi app, HttpClient client)
    {
        var pair = await SetupAsync(client);
        await ScreenProfileAsync(client, pair.Enrollment);
        app.LinkedIn.FailAfterSend = true;
        await client.PostAsync($"/api/enrollments/{pair.Enrollment}/send-introduction", null);
        app.LinkedIn.FailAfterSend = false;

        return pair;
    }

    private static async Task<(Guid Campaign, Guid Enrollment)> StaleUnknownIntroductionAsync(TestApi app, HttpClient client)
    {
        var pair = await UnknownIntroductionAsync(app, client);
        await InDatabaseAsync(
            app,
            db => db.Messages.Where(x => x.EnrollmentId == pair.Enrollment)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.AttemptedAt, DateTimeOffset.UtcNow.AddMinutes(-10))));
        app.LinkedIn.SyncSnapshot = new LinkedInSyncSnapshot(new LinkedInContactStatus(true, true, false), null, []);

        return pair;
    }
}