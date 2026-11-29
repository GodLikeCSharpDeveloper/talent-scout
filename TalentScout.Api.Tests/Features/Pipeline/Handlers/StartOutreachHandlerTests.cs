namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class StartOutreachHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Started_candidate_is_contacted_even_when_candidate_auto_approval_is_off()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client, false, false);
        await ScreenProfileAsync(client, enrollment);

        // Act
        await client.StartOutreachAsync(campaign, enrollment);
        var scheduled = await IsScheduledAsync(app, enrollment);
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.True(scheduled);
        Assert.Single(app.LinkedIn.Sent);
    }
}