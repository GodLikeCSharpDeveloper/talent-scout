using System.Net;

namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class RejectInterviewInvitationsHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Rejected_invitation_is_held_even_with_auto_approval()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client, true);

        // Act
        await client.RejectInvitationsAsync(campaign, enrollment);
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
    public async Task Duplicate_selection_is_invalid()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);

        // Act
        var response = await client.PostRejectInvitationsAsync(campaign, enrollment, enrollment);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}