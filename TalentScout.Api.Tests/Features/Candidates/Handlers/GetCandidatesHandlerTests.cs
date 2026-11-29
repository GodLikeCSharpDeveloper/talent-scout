using System.Net;

namespace TalentScout.Api.Tests.Features.Candidates.Handlers;

public sealed class GetCandidatesHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Oversized_page_is_rejected()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await client.GetAsync("/api/candidates?pageSize=10000");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}