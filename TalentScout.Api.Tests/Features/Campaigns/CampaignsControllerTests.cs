namespace TalentScout.Api.Tests.Features.Campaigns;

public sealed class CampaignsControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("GET", "/api/campaigns/{0}", null)]
    [InlineData("PUT", "/api/campaigns/{0}", "{\"name\":\"Taken\",\"jobTitle\":\"Dev\",\"description\":\"D\",\"requirements\":\"R\",\"searchQuery\":\"Q\",\"location\":\"L\",\"recruiter\":\"R\",\"interviewUrl\":\"https://calendly.com/x/y\"}")]
    [InlineData("PUT", "/api/campaigns/{0}/status", "{\"status\":\"Paused\"}")]
    [InlineData("PUT", "/api/campaigns/{0}/ai-settings", "{\"systemPrompt\":\"Taken\"}")]
    [InlineData("PUT", "/api/campaigns/{0}/approval-settings", "{\"autoApproveCandidates\":false}")]
    public async Task Campaign_of_another_workspace_is_hidden(string method, string path, string? body)
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (campaign, _) = await SetupAsync(owner);

        // Act
        var response = await stranger.SendJsonAsync(method, string.Format(path, campaign), body);

        // Assert
        await response.AssertHiddenAsync();
    }

    [Fact]
    public async Task Campaign_list_contains_only_campaigns_of_the_current_workspace()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (campaign, _) = await SetupAsync(owner);

        // Act
        var own = await owner.GetStringAsync("/api/campaigns");
        var foreign = await JsonAsync(await stranger.GetAsync("/api/campaigns"));

        // Assert
        Assert.Contains(campaign.ToString(), own);
        Assert.Empty(foreign.AsArray());
    }
}