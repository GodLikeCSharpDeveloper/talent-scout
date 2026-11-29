using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace TalentScout.Api.Tests.Features.Candidates.Handlers;

public sealed class ImportCandidateHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Duplicate_profile_with_a_different_url_form_returns_the_same_identity()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var slug = Guid.NewGuid().ToString();
        var profile = new { externalId = slug, profileUrl = "https://linkedin.com/in/" + slug + "/?trk=one", name = "Candidate", headline = "Developer", location = "Europe", experience = "C#" };

        // Act
        var first = await JsonAsync(await client.PostAsJsonAsync("/api/candidates", profile));
        var second = await JsonAsync(await client.PostAsJsonAsync("/api/candidates", profile with { profileUrl = "https://www.linkedin.com/in/" + slug + "?trk=two" }));

        // Assert
        Assert.Equal(first["id"]!.ToString(), second["id"]!.ToString());
    }

    [Fact]
    public async Task Invalid_profile_is_rejected_with_field_errors_before_it_is_saved()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var externalId = Guid.NewGuid().ToString();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/candidates",
            new { externalId, profileUrl = "https://example.com/in/test", name = " ", headline = "Developer", location = "Europe", experience = "C#" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.NotNull(problem["errors"]!["ProfileUrl"]);
        Assert.NotNull(problem["errors"]!["Name"]);
        Assert.False(await InDatabaseAsync(app, db => db.Candidates.AnyAsync(x => x.ExternalId == externalId)));
        Assert.Empty(app.LinkedIn.Sent);
    }
}