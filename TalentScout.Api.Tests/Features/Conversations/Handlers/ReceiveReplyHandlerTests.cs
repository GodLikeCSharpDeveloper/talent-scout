using System.Net;
using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Conversations.Handlers;

public sealed class ReceiveReplyHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Empty_reply_returns_field_errors_before_enrollment_lookup()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await client.PostAsJsonAsync($"/api/enrollments/{Guid.NewGuid()}/messages/replies", new { externalMessageId = "", content = " " });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.NotNull(problem["errors"]!["ExternalMessageId"]);
        Assert.NotNull(problem["errors"]!["Content"]);
    }

    [Fact]
    public async Task Duplicate_reply_is_stored_once()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await SendIntroductionAsync(client, enrollment);
        var reply = new { externalMessageId = "positive-" + enrollment, content = "Tell me more" };

        // Act
        var first = await JsonAsync(await client.PostAsJsonAsync($"/api/enrollments/{enrollment}/messages/replies", reply));
        var second = await JsonAsync(await client.PostAsJsonAsync($"/api/enrollments/{enrollment}/messages/replies", reply));

        // Assert
        Assert.Equal(first["id"]!.ToString(), second["id"]!.ToString());
        var messages = await JsonAsync(await client.GetAsync($"/api/enrollments/{enrollment}/messages"));
        Assert.Equal(2, messages.AsArray().Count);
    }
}