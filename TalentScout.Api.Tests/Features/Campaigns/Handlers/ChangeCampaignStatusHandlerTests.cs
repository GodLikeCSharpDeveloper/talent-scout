using System.Net;

namespace TalentScout.Api.Tests.Features.Campaigns.Handlers;

public sealed class ChangeCampaignStatusHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Stopped_campaign_is_terminal()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);
        await client.SetCampaignStatusAsync(campaign, "Stopped");

        // Act
        var response = await client.PutCampaignStatusAsync(campaign, "Active");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}