using System.Net;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Conversations.Handlers;

public sealed class SendInterviewInvitationHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Interested_candidate_receives_the_interview_invitation()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var status = await SendInvitationAsync(client, enrollment);

        // Assert
        Assert.Equal("InterviewInvitationSent", status);
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Fact]
    public async Task Repeated_invitation_requests_send_only_one_invitation()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var first = await SendInvitationAsync(client, enrollment);
        var second = await SendInvitationAsync(client, enrollment);

        // Assert
        Assert.Equal("InterviewInvitationSent", first);
        Assert.Equal("InterviewInvitationSent", second);
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Theory]
    [InlineData(Interest.NotInterested, 0.99)]
    [InlineData(Interest.Ambiguous, 0.99)]
    [InlineData(Interest.Interested, 0.2)]
    public async Task Negative_ambiguous_and_low_confidence_replies_do_not_trigger_invitations(Interest interest, double confidence)
    {
        // Arrange
        await using var app = CreateApi();
        app.Ai.Interest = interest;
        app.Ai.Confidence = (decimal)confidence;
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await client.ReceiveReplyToIntroductionAsync(enrollment);
        await AnalyzeReplyAsync(client, enrollment);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-interview-invitation");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Invitation_is_rejected_while_a_reply_is_not_analyzed()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await client.ReceiveReplyToIntroductionAsync(enrollment);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-interview-invitation");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Invitation_is_rejected_until_approved_when_invitation_auto_approval_is_off()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-interview-invitation");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Concurrent_invitation_commands_deliver_the_link_only_once()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostEnrollmentCommandAsync(enrollment, "send-interview-invitation")));

        // Assert
        Assert.All(responses, r => Assert.True(r.IsSuccessStatusCode || r.StatusCode == HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }
}