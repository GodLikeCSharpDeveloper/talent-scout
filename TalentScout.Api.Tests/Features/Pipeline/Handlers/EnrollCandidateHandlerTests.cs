using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class EnrollCandidateHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Duplicate_enrollment_returns_the_same_identity()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, existing) = await SetupAsync(client);
        var candidate = (await JsonAsync(await client.GetAsync($"/api/enrollments/{existing}")))["candidateId"]!.ToString();
        var request = new { candidateId = candidate };

        // Act
        var first = await JsonAsync(await client.PostAsJsonAsync($"/api/campaigns/{campaign}/candidates", request));
        var second = await JsonAsync(await client.PostAsJsonAsync($"/api/campaigns/{campaign}/candidates", request));

        // Assert
        Assert.Equal(existing.ToString(), first["id"]!.ToString());
        Assert.Equal(first["id"]!.ToString(), second["id"]!.ToString());
    }
}