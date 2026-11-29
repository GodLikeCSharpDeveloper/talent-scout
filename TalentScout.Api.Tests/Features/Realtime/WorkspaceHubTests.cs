using System.Net;

namespace TalentScout.Api.Tests.Features.Realtime;

public sealed class WorkspaceHubTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Hub_rejects_an_invalid_ticket()
    {
        // Arrange
        await using var app = CreateApi();
        using var anonymous = app.CreateClient();

        // Act
        var response = await anonymous.GetAsync("/hubs/workspace?access_token=invalid");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Hub_pushes_committed_campaign_changes_without_leaking_the_api_key()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var hub = await WorkspaceHubClient.ConnectAsync(app, client);

        // Act
        await SetupAsync(client);
        var changes = await hub.WaitForAsync("WorkspaceChanged");

        // Assert
        Assert.Contains("Campaign", changes.SelectMany(change => change["arguments"]![0]!["entities"]!.AsArray()).Select(entity => entity!.ToString()));
        Assert.DoesNotContain(TestApi.ApiKey, hub.Frames);
    }
}