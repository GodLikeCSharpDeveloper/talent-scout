using System.Net;

namespace TalentScout.Api.Tests.Features.Conversations.Handlers;

public sealed class SendIntroductionHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Screened_candidate_receives_the_introduction()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var status = await SendIntroductionAsync(client, enrollment);

        // Assert
        Assert.Equal("AwaitingReply", status);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Concurrent_processing_cannot_send_two_initial_messages()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostEnrollmentCommandAsync(enrollment, "send-introduction")));

        // Assert
        Assert.All(responses, response => Assert.True(response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict, response.StatusCode.ToString()));
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Paused_campaign_cannot_send_messages()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await client.SetCampaignStatusAsync(campaign, "Paused");

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Rejected_profile_cannot_be_contacted()
    {
        // Arrange
        await using var app = CreateApi();
        app.Ai.MeetsRequirements = false;
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Introduction_command_cannot_implicitly_screen_a_profile()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Found", await GetStatusAsync(client, enrollment));
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Repeated_introduction_command_never_analyzes_a_reply_or_sends_another_message()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await client.ReceiveReplyToIntroductionAsync(enrollment);

        // Act
        var status = await SendIntroductionAsync(client, enrollment);

        // Assert
        Assert.Equal("AwaitingReply", status);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Introduction_is_rejected_until_the_candidate_is_approved()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client, false, false);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(app.LinkedIn.Sent);
    }
}