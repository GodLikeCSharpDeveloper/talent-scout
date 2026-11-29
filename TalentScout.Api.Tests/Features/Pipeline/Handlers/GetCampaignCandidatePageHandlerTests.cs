using System.Net;

namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class GetCampaignCandidatePageHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("999")]
    [InlineData("untrusted-column")]
    public async Task Unknown_sort_field_is_rejected(string sortBy)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client, false);

        // Act
        var response = await client.GetAsync($"/api/campaigns/{campaign}/candidates/page?sortBy={sortBy}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}