using System.Net;

namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class ApproveInterviewInvitationsHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Approved_invitation_is_sent_even_when_candidate_auto_approval_is_off()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveCandidates = false });

        // Act
        await client.ApproveInvitationsAsync(campaign, enrollment);
        var queue = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates?status=Interested&invitationApprovalStatus=Approved"));
        var scheduled = await IsScheduledAsync(app, enrollment);
        await app.ClearSendDelayAsync(campaign);
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Single(queue.AsArray());
        Assert.True(scheduled);
        Assert.Equal("InterviewInvitationSent", await GetStatusAsync(client, enrollment));
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Fact]
    public async Task Approving_a_rejected_invitation_delivers_it_without_auto_approval()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await client.RejectInvitationsAsync(campaign, enrollment);
        await app.ClearSendDelayAsync(campaign);

        // Act
        await client.ApproveInvitationsAsync(campaign, enrollment);
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveInterviewInvitations = false });
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Fact]
    public async Task Selection_with_a_foreign_candidate_is_not_found_and_saves_no_decision()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var first = await InterestedAsync(client);
        var other = await InterestedAsync(client);

        // Act
        var response = await client.PostApproveInvitationsAsync(first.Campaign, first.Enrollment, other.Enrollment);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Pending", (await client.GetEnrollmentAsync(first.Enrollment))["invitationApprovalStatus"]!.ToString());
    }

    [Fact]
    public async Task Approval_is_rejected_while_a_reply_awaits_analysis()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);
        await ReplyAsync(client, enrollment);

        // Act
        var response = await client.PostApproveInvitationsAsync(campaign, enrollment);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Empty_selection_is_invalid()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await InterestedAsync(client);

        // Act
        var response = await client.PostApproveInvitationsAsync(campaign);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}