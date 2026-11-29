using Microsoft.EntityFrameworkCore;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Shared;

namespace TalentScout.Api.Tests.Features.Pipeline;

public sealed class StartFirstContactTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData(ConnectionInvitationStatus.Declined)]
    [InlineData(ConnectionInvitationStatus.Withdrawn)]
    [InlineData(null)]
    public async Task Closed_connection_request_is_not_resent_automatically(ConnectionInvitationStatus? providerStatus)
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await AdvanceAsync(app, enrollment);
        await app.SynchronizeInvitationStatusAsync(client, enrollment, providerStatus);
        await app.ClearSendDelayAsync(campaign);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Single(app.LinkedIn.Invitations);
    }

    [Fact]
    public async Task Unapproved_candidate_receives_no_connection_request()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client, false);
        await ScreenProfileAsync(client, enrollment);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Empty(app.LinkedIn.Invitations);
        Assert.Equal(0, app.Ai.ConnectionNoteCalls);
    }

    [Fact]
    public async Task Approved_candidate_receives_one_AI_connection_note()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client, false);
        await ScreenProfileAsync(client, enrollment);
        await client.StartOutreachAsync(campaign, enrollment);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal(app.Ai.ConnectionNote, Assert.Single(app.LinkedIn.Invitations).Note);
        Assert.Empty(app.LinkedIn.Sent);
        Assert.Equal("Screened", await GetStatusAsync(client, enrollment));
        var conversation = await JsonAsync(await client.GetAsync($"/api/enrollments/{enrollment}/linkedin/conversation"));
        Assert.Equal(app.Ai.ConnectionNote, conversation["connectionNote"]!.ToString());
        Assert.Equal("Sent", conversation["connectionRequestDelivery"]!.ToString());
        var contact = await JsonAsync(await client.GetAsync($"/api/enrollments/{enrollment}/linkedin/contact-status"));
        Assert.True(contact["invitationPending"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Sent_connection_request_is_not_resent_or_regenerated()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (_, enrollment) = await InvitedAsync(app, client);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Single(app.LinkedIn.Invitations);
        Assert.Equal(1, app.Ai.ConnectionNoteCalls);
    }

    [Fact]
    public async Task Accepted_connection_receives_an_introduction_distinct_from_the_note()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InvitedAsync(app, client);
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(true, true, false);
        await app.ClearSendDelayAsync(campaign);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal("AwaitingReply", await GetStatusAsync(client, enrollment));
        Assert.NotEqual(app.Ai.ConnectionNote, Assert.Single(app.LinkedIn.Sent).Text);
    }

    [Fact]
    public async Task Accepted_connection_receives_the_introduction_only_once()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InvitedAsync(app, client);
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(true, true, false);
        await app.ClearSendDelayAsync(campaign);

        // Act
        await AdvanceAsync(app, enrollment);
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Single(app.LinkedIn.Sent);
        Assert.Single(app.LinkedIn.Invitations);
    }

    [Fact]
    public async Task Unknown_invitation_outcome_is_visible_and_never_automatically_retried()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        app.LinkedIn.FailAfterInvitation = true;
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var error = await Record.ExceptionAsync(() => AdvanceAsync(app, enrollment));
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal(503, Assert.IsType<ApiException>(error).Status);
        Assert.Single(app.LinkedIn.Invitations);
        Assert.Empty(app.LinkedIn.Sent);
        var contact = await JsonAsync(await client.GetAsync($"/api/enrollments/{enrollment}/linkedin/contact-status"));
        Assert.Equal("Unknown", contact["connectionRequestDelivery"]!.ToString());
    }

    [Fact]
    public async Task Existing_pending_invitation_sends_nothing()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, true);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Empty(app.LinkedIn.Invitations);
        Assert.Equal(0, app.Ai.ConnectionNoteCalls);
    }

    [Fact]
    public async Task Outbound_spacing_defers_the_invitation_after_generating_the_note()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await DelayOutboundAsync(app, campaign);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Empty(app.LinkedIn.Invitations);
        Assert.Equal(1, app.Ai.ConnectionNoteCalls);
    }

    [Fact]
    public async Task Deferred_invitation_reuses_the_saved_note()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await DelayOutboundAsync(app, campaign);
        await AdvanceAsync(app, enrollment);
        await app.ClearSendDelayAsync(campaign);

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Single(app.LinkedIn.Invitations);
        Assert.Equal(1, app.Ai.ConnectionNoteCalls);
    }

    private static async Task<(Guid Campaign, Guid Enrollment)> InvitedAsync(TestApi app, HttpClient client)
    {
        var (campaign, enrollment) = await SetupAsync(client, false);
        await ScreenProfileAsync(client, enrollment);
        await client.StartOutreachAsync(campaign, enrollment);
        await AdvanceAsync(app, enrollment);

        return (campaign, enrollment);
    }

    private static Task DelayOutboundAsync(TestApi app, Guid campaign)
    {
        return InDatabaseAsync(
            app,
            db => db.Campaigns.Where(x => x.Id == campaign)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextOutboundAt, DateTimeOffset.UtcNow.AddHours(1))));
    }
}