namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class GetCampaignCandidatesHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("Screened", 1)]
    [InlineData("Interested", 0)]
    public async Task Controller_query_binding_preserves_pagination_defaults_and_status_filter(string status, int expected)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var candidates = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates?status={status}"));

        // Assert
        Assert.Equal(expected, candidates.AsArray().Count);
    }
}