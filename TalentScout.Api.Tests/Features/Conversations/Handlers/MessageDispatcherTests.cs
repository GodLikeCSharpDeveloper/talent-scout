using System.Net;
using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Conversations.Handlers;

public sealed class MessageDispatcherTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Known_account_block_defers_delivery_without_claiming_an_unknown_send()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await account.Health.BlockAsync(LinkedInRestrictionScope.Account, "disconnected", "Reconnect LinkedIn", null, CancellationToken.None);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var message = await InDatabaseAsync(app, db => db.Messages.SingleAsync(x => x.EnrollmentId == enrollment));
        Assert.Equal(DeliveryStatus.Pending, message.Delivery);
        Assert.Null(message.AttemptedAt);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Failure_after_sending_marks_the_delivery_outcome_unknown()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.FailAfterSend = true;
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var messages = await JsonAsync(await client.GetAsync($"/api/enrollments/{enrollment}/messages"));
        Assert.Equal("Unknown", messages[0]!["delivery"]!.ToString());
    }

    [Fact]
    public async Task Unknown_send_outcome_is_not_automatically_retried()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.FailAfterSend = true;
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await client.PostEnrollmentCommandAsync(enrollment, "send-introduction");
        await app.ClearSendDelayAsync(campaign);

        // Act
        await SendIntroductionAsync(client, enrollment);

        // Assert
        Assert.Single(app.LinkedIn.Sent);
        var messages = await JsonAsync(await client.GetAsync($"/api/enrollments/{enrollment}/messages"));
        Assert.Equal("Unknown", messages[0]!["delivery"]!.ToString());
    }
}