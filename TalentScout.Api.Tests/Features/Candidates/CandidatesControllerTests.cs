using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TalentScout.Api.Tests.Features.Candidates;

public sealed class CandidatesControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("POST", "/api/campaigns/{0}/search", "{\"limit\":1}")]
    [InlineData("GET", "/api/campaigns/{0}/search-batches", null)]
    public async Task Campaign_search_of_another_workspace_is_hidden(string method, string path, string? body)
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

    [Theory]
    [InlineData("POST", "/api/enrollments/{0}/screen-profile", null)]
    [InlineData("POST", "/api/enrollments/{0}/rescreen-profile", null)]
    public async Task Profile_screening_of_another_workspace_is_hidden(string method, string path, string? body)
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (_, enrollment) = await SetupAsync(owner);

        // Act
        var response = await stranger.SendJsonAsync(method, string.Format(path, enrollment), body);

        // Assert
        await response.AssertHiddenAsync();
    }

    [Fact]
    public async Task Candidates_of_another_workspace_are_hidden()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        await SetupAsync(owner);
        var candidate = Assert.Single((await JsonAsync(await owner.GetAsync("/api/candidates"))).AsArray())!["id"]!.ToString();

        // Act
        var list = await JsonAsync(await stranger.GetAsync("/api/candidates"));
        var single = await stranger.GetAsync($"/api/candidates/{candidate}");

        // Assert
        Assert.Empty(list.AsArray());
        await single.AssertHiddenAsync();
    }

    [Fact]
    public async Task Same_profile_is_stored_separately_for_each_workspace()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var externalId = Guid.NewGuid().ToString();

        // Act
        var first = await ImportAsync(owner, externalId);
        var second = await ImportAsync(stranger, externalId);

        // Assert
        Assert.Equal(first["externalId"]!.ToString(), second["externalId"]!.ToString());
        Assert.NotEqual(first["id"]!.ToString(), second["id"]!.ToString());
    }

    private static async Task<JsonNode> ImportAsync(HttpClient client, string externalId)
    {
        return await JsonAsync(
            await client.PostAsJsonAsync(
                "/api/candidates",
                new { externalId, profileUrl = "https://www.linkedin.com/in/" + externalId, name = "Shared", headline = "Dev", location = "Europe", experience = "C#" }));
    }
}