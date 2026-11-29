namespace TalentScout.Api.Tests.Features.Conversations.Handlers;

public sealed class InterviewInvitationFactoryTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Invitation_link_tracks_the_booking_token_instead_of_the_enrollment()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await app.ClearSendDelayAsync(campaign);

        // Act
        await SendInvitationAsync(client, enrollment);

        // Assert
        var token = await InDatabaseAsync(app, async db => (await db.Enrollments.FindAsync(enrollment))!.InterviewBookingToken!.Value);
        var text = app.LinkedIn.Sent.Last().Text;
        Assert.Contains("utm_content=" + token.ToString("N"), text);
        Assert.DoesNotContain("utm_content=" + enrollment, text);
        var page = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates/page"));
        Assert.Equal("InterviewLinkSent", page["items"]![0]!["linkedInStatus"]!.ToString());
    }
}