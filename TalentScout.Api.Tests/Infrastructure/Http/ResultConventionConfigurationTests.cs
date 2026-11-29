using System.Net;
using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Infrastructure.Http;

public sealed class ResultConventionConfigurationTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Expected_failures_are_mapped_to_problem_details_with_a_trace_identifier()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await client.GetAsync($"/api/campaigns/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.ReadProblemAsync();
        Assert.Equal("NotFound", problem["title"]!.ToString());
        Assert.Equal(404, problem["status"]!.GetValue<int>());
        Assert.NotNull(problem["traceId"]);
    }

    [Fact]
    public async Task Fluent_validation_errors_are_returned_as_field_errors()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/campaigns",
            new
            {
                name = "Campaign", jobTitle = "Developer", description = "Build APIs", requirements = "C#",
                searchQuery = "C#", location = "Europe", recruiter = "Recruiter", minimumFitScore = 1.5m
            });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.ReadProblemAsync();
        Assert.NotNull(problem["errors"]!["MinimumFitScore"]);
    }
}