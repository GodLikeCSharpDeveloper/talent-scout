using Ardalis.Result;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Pipeline;
using TalentScout.Api.Integrations.LinkedIn.Models;

namespace TalentScout.Api.Tests.Features.Pipeline;

public sealed class SendPipelineMessagesHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Paused_campaign_sends_nothing()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await client.SetCampaignStatusAsync(campaign, "Paused");

        // Act
        var result = await InScopeAsync(app, services => services.GetRequiredService<SendPipelineMessagesHandler>().HandleAsync(enrollment, CancellationToken.None));

        // Assert
        Assert.Null(result);
        Assert.Empty(app.LinkedIn.Invitations);
        Assert.Empty(app.LinkedIn.Sent);
        Assert.Equal(0, app.Ai.ConnectionNoteCalls);
    }

    [Fact]
    public async Task Background_step_sends_the_introduction_to_a_screened_profile()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await AdvanceAsync(app, enrollment);

        // Act
        var result = await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal(ResultStatus.Ok, result!.Status);
        Assert.Equal("AwaitingReply", await GetStatusAsync(client, enrollment));
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Screened_candidate_awaiting_manual_approval_is_not_scheduled_or_contacted()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client, false, false);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var scheduled = await IsScheduledAsync(app, enrollment);
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.False(scheduled);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Interested_candidate_awaiting_invitation_approval_is_not_scheduled_or_contacted()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var scheduled = await IsScheduledAsync(app, enrollment);
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.False(scheduled);
        Assert.Single(app.LinkedIn.Sent);
    }
}