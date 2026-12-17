using Microsoft.EntityFrameworkCore;

namespace TalentScout.Api.Tests.Features.Conversations;

public sealed class ConversationsControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("GET", "/api/enrollments/{0}/messages", null)]
    [InlineData("POST", "/api/enrollments/{0}/messages/replies", "{\"externalMessageId\":\"foreign-reply\",\"content\":\"Taken\"}")]
    [InlineData("POST", "/api/enrollments/{0}/send-introduction", null)]
    [InlineData("POST", "/api/enrollments/{0}/analyze-reply", null)]
    [InlineData("POST", "/api/enrollments/{0}/send-interview-invitation", null)]
    public async Task Conversation_of_another_workspace_is_hidden(string method, string path, string? body)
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
    public async Task Message_of_another_workspace_cannot_be_reconciled()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (_, enrollment) = await InterestedAsync(owner);
        var message = await InDatabaseAsync(app, db => db.Messages.Where(x => x.EnrollmentId == enrollment).Select(x => x.Id).FirstAsync());

        // Act
        var response = await stranger.SendJsonAsync("POST", $"/api/messages/{message}/reconcile", "{\"wasSent\":false,\"reason\":\"Taken\"}");

        // Assert
        await response.AssertHiddenAsync();
    }
}