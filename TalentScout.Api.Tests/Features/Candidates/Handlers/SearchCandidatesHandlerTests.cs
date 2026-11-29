using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TalentScout.Api.Tests.Features.Candidates.Handlers;

public sealed class SearchCandidatesHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Search_refills_past_existing_enrollments_without_changing_their_status()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client, false, false);
        var old = Profile();
        app.LinkedIn.SearchPages.Enqueue(new TestProfileSearchPage([old], null));
        var first = await SearchAsync(client, campaign, new { limit = 1 });
        var oldId = Guid.Parse(first["enrollmentIds"]![0]!.ToString());
        await ScreenProfileAsync(client, oldId);
        await client.ExcludeAsync(campaign, oldId);
        app.LinkedIn.SearchPages.Enqueue(new TestProfileSearchPage([old, Profile()], "page-two"));
        app.LinkedIn.SearchPages.Enqueue(new TestProfileSearchPage([Profile()], null));

        // Act
        var result = await SearchAsync(client, campaign, new { limit = 2 });

        // Assert
        Assert.Equal(2, result["addedCount"]!.GetValue<int>());
        Assert.Equal(1, result["skippedCount"]!.GetValue<int>());
        Assert.Equal(2, result["pagesScanned"]!.GetValue<int>());
        Assert.Equal("TargetReached", result["stopReason"]!.ToString());
        Assert.Equal("page-two", app.LinkedIn.Searches[^1].Cursor);
        var existing = await client.GetEnrollmentAsync(oldId);
        Assert.Equal("Excluded", existing["approvalStatus"]!.ToString());
        Assert.Equal(first["searchBatchId"]!.ToString(), existing["searchBatchId"]!.ToString());
        var batch = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates?searchBatchId={result["searchBatchId"]}"));
        Assert.Equal(2, batch.AsArray().Count);
    }

    [Theory]
    [InlineData(true, "RepeatedCursor")]
    [InlineData(false, "ScanLimitReached")]
    public async Task Search_stops_on_repeated_cursors_or_scan_limit(bool repeated, string expected)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client, false, false);
        var old = Profile();
        app.LinkedIn.SearchPages.Enqueue(new TestProfileSearchPage([old], null));
        await SearchAsync(client, campaign, new { limit = 1 });
        app.LinkedIn.SearchPages.Enqueue(new TestProfileSearchPage([old], "same"));
        app.LinkedIn.SearchPages.Enqueue(new TestProfileSearchPage([old], "same"));

        // Act
        var result = await SearchAsync(client, campaign, new { limit = 1, maxProfilesToScan = repeated ? 10 : 1 });

        // Assert
        Assert.Equal(expected, result["stopReason"]!.ToString());
        Assert.Equal(0, result["addedCount"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Search_completion_pushes_a_notification_with_count_and_approval_mode(bool automatic)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client, automatic);
        await using var hub = await WorkspaceHubClient.ConnectAsync(app, client);
        app.LinkedIn.SearchPages.Enqueue(new TestProfileSearchPage([Profile()], null));

        // Act
        await SearchAsync(client, campaign, new { limit = 1 });
        var notifications = await hub.WaitForAsync("WorkspaceNotification");

        // Assert
        var notification = Assert.Single(notifications)["arguments"]![0]!;
        Assert.Equal("SearchCompleted", notification["type"]!.ToString());
        Assert.Equal(1, notification["count"]!.GetValue<int>());
        Assert.Equal(automatic, notification["automaticApproval"]!.GetValue<bool>());
        Assert.Equal(campaign.ToString(), notification["campaignId"]!.ToString());
        Assert.Equal("Backend team", notification["campaignName"]!.ToString());
        Assert.DoesNotContain(TestApi.ApiKey, hub.Frames);
    }

    private static async Task<JsonNode> SearchAsync(HttpClient client, Guid campaign, object request)
    {
        return await JsonAsync(await client.PostAsJsonAsync($"/api/campaigns/{campaign}/search", request));
    }
}