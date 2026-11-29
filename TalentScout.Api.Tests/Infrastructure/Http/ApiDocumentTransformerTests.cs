namespace TalentScout.Api.Tests.Infrastructure.Http;

public sealed class ApiDocumentTransformerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task OpenApi_document_exposes_explicit_stage_commands_only()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var spec = await JsonAsync(await client.GetAsync("/openapi/v1.json"));

        // Assert
        var paths = spec["paths"]!;
        Assert.NotNull(paths["/api/campaigns"]);
        Assert.Null(paths["/api/enrollments/{id}/process"]);
        Assert.NotNull(paths["/api/enrollments/{id}/screen-profile"]);
        Assert.NotNull(paths["/api/enrollments/{id}/send-introduction"]);
        Assert.NotNull(paths["/api/enrollments/{id}/analyze-reply"]);
        Assert.NotNull(paths["/api/enrollments/{id}/send-interview-invitation"]);
    }
}