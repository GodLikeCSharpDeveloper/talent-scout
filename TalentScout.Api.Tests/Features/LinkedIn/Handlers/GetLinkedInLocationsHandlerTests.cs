using System.Net;

namespace TalentScout.Api.Tests.Features.LinkedIn.Handlers;

public sealed class GetLinkedInLocationsHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Locations_are_cached_case_insensitively()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var query = "Test" + Guid.NewGuid().ToString("N");

        // Act
        var first = await JsonAsync(await client.GetAsync($"/api/integrations/linkedin/locations?query={query}"));
        var second = await JsonAsync(await client.GetAsync($"/api/integrations/linkedin/locations?query={query.ToLowerInvariant()}"));

        // Assert
        Assert.Equal(first.ToJsonString(), second.ToJsonString());
        Assert.Single(app.LinkedIn.LocationQueries);
    }

    [Fact]
    public async Task Too_short_query_is_rejected()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await client.GetAsync("/api/integrations/linkedin/locations?query=a");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}