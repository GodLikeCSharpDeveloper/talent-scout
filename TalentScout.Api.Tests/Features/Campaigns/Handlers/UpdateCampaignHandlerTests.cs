using System.Net;
using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Campaigns.Handlers;

public sealed class UpdateCampaignHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    private static readonly object Edit = new
    {
        name = "Updated role", jobTitle = "Senior engineer", description = "Updated details", requirements = "C#", searchQuery = "C#", location = "Kyiv",
        locationId = "selected-location-id", recruiter = "Recruiter", minimumFitScore = 0.4m, systemPrompt = "Be concise"
    };

    [Fact]
    public async Task Active_campaign_cannot_be_edited()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);

        // Act
        var response = await client.PutAsJsonAsync($"/api/campaigns/{campaign}", Edit);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Paused_campaign_edit_updates_fields_and_preserves_status()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);
        await client.SetCampaignStatusAsync(campaign, "Paused");

        // Act
        var updated = await JsonAsync(await client.PutAsJsonAsync($"/api/campaigns/{campaign}", Edit));

        // Assert
        Assert.Equal("Paused", updated["status"]!.ToString());
        Assert.Equal("Updated role", updated["name"]!.ToString());
        Assert.Equal("selected-location-id", updated["locationId"]!.ToString());
        Assert.Equal(0.4m, updated["minimumFitScore"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Stopped_campaign_cannot_be_edited()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);
        await client.SetCampaignStatusAsync(campaign, "Paused");
        await client.SetCampaignStatusAsync(campaign, "Stopped");

        // Act
        var response = await client.PutAsJsonAsync($"/api/campaigns/{campaign}", Edit);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}