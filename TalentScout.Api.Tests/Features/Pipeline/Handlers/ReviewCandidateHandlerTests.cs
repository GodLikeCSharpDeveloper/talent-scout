using System.Net.Http.Json;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Pipeline.Handlers;

public sealed class ReviewCandidateHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Manual_review_can_confirm_interest()
    {
        // Arrange
        await using var app = CreateApi();
        app.Ai.Interest = Interest.Ambiguous;
        using var client = await app.StartAsync();
        var (_, enrollment) = await NeedsReviewAsync(client);

        // Act
        var result = await JsonAsync(await ConfirmInterestAsync(client, enrollment));

        // Assert
        Assert.Equal("Interested", result["status"]!.ToString());
        Assert.Equal("Interested", await GetStatusAsync(client, enrollment));
    }

    [Fact]
    public async Task Manually_confirmed_interest_sends_the_invitation_without_repeating_the_initial_message()
    {
        // Arrange
        await using var app = CreateApi();
        app.Ai.Interest = Interest.Ambiguous;
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await NeedsReviewAsync(client);
        (await ConfirmInterestAsync(client, enrollment)).EnsureSuccessStatusCode();
        await app.ClearSendDelayAsync(campaign);

        // Act
        var status = await SendInvitationAsync(client, enrollment);

        // Assert
        Assert.Equal("InterviewInvitationSent", status);
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    private static async Task<(Guid Campaign, Guid Enrollment)> NeedsReviewAsync(HttpClient client)
    {
        var pair = await SetupAsync(client);
        await client.ReceiveReplyToIntroductionAsync(pair.Enrollment);
        await AnalyzeReplyAsync(client, pair.Enrollment);

        return pair;
    }

    private static Task<HttpResponseMessage> ConfirmInterestAsync(HttpClient client, Guid enrollment)
    {
        return client.PostAsJsonAsync($"/api/enrollments/{enrollment}/review", new { decision = "Interested", reason = "Candidate confirmed interest during a call." });
    }
}