using System.Net;

namespace TalentScout.Api.Tests.Features.LinkedIn;

public sealed class LinkedInConversationsControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("GET", "/api/enrollments/{0}/linkedin/conversation", null)]
    [InlineData("PUT", "/api/enrollments/{0}/linkedin/conversation", "{\"chatId\":\"chat\"}")]
    [InlineData("GET", "/api/enrollments/{0}/linkedin/contact-status", null)]
    [InlineData("POST", "/api/enrollments/{0}/linkedin/sync", null)]
    [InlineData("POST", "/api/enrollments/{0}/linkedin/connection-request", "{}")]
    public async Task LinkedIn_conversation_of_another_workspace_is_hidden(string method, string path, string? body)
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (_, enrollment) = await SetupAsync(owner);

        // Act
        var response = await stranger.SendJsonAsync(method, string.Format(path, enrollment), body);

        // Assert
        await response.AssertHiddenAsync();
    }

    [Fact]
    public async Task Outreach_of_another_workspace_cannot_be_retried()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (_, enrollment) = await SetupAsync(owner);

        // Act
        var response = await stranger.SendJsonAsync("POST", $"/api/enrollments/{enrollment}/linkedin/retry", "{\"confirmNotSent\":true}");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(app.LinkedIn.Sent);
    }
}