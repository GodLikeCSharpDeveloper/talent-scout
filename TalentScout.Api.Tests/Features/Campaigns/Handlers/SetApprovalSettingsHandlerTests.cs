using System.Net;

namespace TalentScout.Api.Tests.Features.Campaigns.Handlers;

public sealed class SetApprovalSettingsHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Enabling_candidate_auto_approval_picks_up_previously_screened_candidates()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client, false, false);
        await ScreenProfileAsync(client, enrollment);

        // Act
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveCandidates = true });
        var scheduled = await IsScheduledAsync(app, enrollment);
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.True(scheduled);
        Assert.Single(app.LinkedIn.Sent);
        Assert.Equal("Automatic", (await client.GetEnrollmentAsync(enrollment))["approvalStatus"]!.ToString());
    }

    [Fact]
    public async Task Enabling_invitation_auto_approval_picks_up_waiting_interested_candidates()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);

        // Act
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = true });
        var scheduled = await IsScheduledAsync(app, enrollment);
        var status = await SendInvitationAsync(client, enrollment);

        // Assert
        Assert.True(scheduled);
        Assert.Equal("Interested", status);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Disabling_invitation_auto_approval_holds_an_already_prepared_invitation()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = true });
        await SendInvitationAsync(client, enrollment);

        // Act
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = false });
        await app.ClearSendDelayAsync(campaign);
        var scheduled = await IsScheduledAsync(app, enrollment);
        await AdvanceAsync(app, enrollment);
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-interview-invitation");

        // Assert
        Assert.False(scheduled);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Re_enabling_invitation_auto_approval_delivers_the_held_invitation()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = true });
        await SendInvitationAsync(client, enrollment);
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = false });
        await app.ClearSendDelayAsync(campaign);
        await AdvanceAsync(app, enrollment);

        // Act
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = true });
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal(2, app.LinkedIn.Sent.Count);
        Assert.Equal("Automatic", (await client.GetEnrollmentAsync(enrollment))["invitationApprovalStatus"]!.ToString());
    }

    [Fact]
    public async Task Updating_only_the_candidate_flag_preserves_the_invitation_flag()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);

        // Act
        var settings = await JsonAsync(await client.PutApprovalSettingsAsync(campaign, new { autoApproveCandidates = false }));

        // Assert
        Assert.False(settings["autoApproveCandidates"]!.GetValue<bool>());
        Assert.True(settings["autoApproveInterviewInvitations"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Updating_only_the_invitation_flag_preserves_the_candidate_flag()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveCandidates = false });

        // Act
        var settings = await JsonAsync(await client.PutApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = false }));

        // Assert
        Assert.False(settings["autoApproveCandidates"]!.GetValue<bool>());
        Assert.False(settings["autoApproveInterviewInvitations"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Empty_settings_are_rejected()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);

        // Act
        var response = await client.PutApprovalSettingsAsync(campaign, new { });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}