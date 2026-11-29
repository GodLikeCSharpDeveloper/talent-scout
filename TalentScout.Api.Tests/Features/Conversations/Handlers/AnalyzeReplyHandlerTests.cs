using System.Net;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Conversations.Handlers;

public sealed class AnalyzeReplyHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Positive_reply_marks_the_candidate_interested_without_sending_an_invitation()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await client.ReceiveReplyToIntroductionAsync(enrollment);

        // Act
        var status = await AnalyzeReplyAsync(client, enrollment);

        // Assert
        Assert.Equal("Interested", status);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Theory]
    [InlineData(Interest.NotInterested, 0.99, "NotInterested")]
    [InlineData(Interest.Ambiguous, 0.99, "NeedsReview")]
    [InlineData(Interest.Interested, 0.2, "NeedsReview")]
    public async Task Negative_ambiguous_and_low_confidence_replies_are_not_marked_interested(Interest interest, double confidence, string expected)
    {
        // Arrange
        await using var app = CreateApi();
        app.Ai.Interest = interest;
        app.Ai.Confidence = (decimal)confidence;
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await client.ReceiveReplyToIntroductionAsync(enrollment);

        // Act
        var status = await AnalyzeReplyAsync(client, enrollment);

        // Assert
        Assert.Equal(expected, status);
    }

    [Fact]
    public async Task Invalid_ai_confidence_cannot_trigger_an_invitation()
    {
        // Arrange
        await using var app = CreateApi();
        app.Ai.Confidence = 2;
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await client.ReceiveReplyToIntroductionAsync(enrollment);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "analyze-reply");

        // Assert
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Single(app.LinkedIn.Sent);
    }
}