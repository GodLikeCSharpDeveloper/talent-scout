using System.Net;

namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class ExcludeCandidatesHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Excluded_candidate_is_never_contacted_even_when_candidate_auto_approval_is_on()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client, true, false);
        await ScreenProfileAsync(client, enrollment);

        // Act
        await client.ExcludeAsync(campaign, enrollment);
        var scheduled = await IsScheduledAsync(app, enrollment);
        await AdvanceAsync(app, enrollment);
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");

        // Assert
        Assert.False(scheduled);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(app.LinkedIn.Sent);
    }
}