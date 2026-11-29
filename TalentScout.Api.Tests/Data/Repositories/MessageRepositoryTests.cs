using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Tests.Data.Repositories;

public sealed class MessageRepositoryTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Send_interval_defers_an_invitation_until_the_campaign_is_allowed_to_send()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await InterestedAsync(client, true);

        // Act
        var status = await SendInvitationAsync(client, enrollment);

        // Assert
        Assert.Equal("Interested", status);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Daily_limit_prevents_further_delivery_attempts()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await AddSentIntroductionsAsync(app, campaign, 49);
        await app.ClearSendDelayAsync(campaign);

        // Act
        var status = await SendInvitationAsync(client, enrollment);

        // Assert
        Assert.Equal("Interested", status);
        Assert.Single(app.LinkedIn.Sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delivery_claim_reloads_permissions_when_the_caller_has_stale_campaign_settings(bool invitation)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollmentId) = invitation ? await PrepareInvitationAsync(client) : await PrepareIntroductionAsync(app, client);
        using var staleScope = app.Services.CreateScope();
        var enrollment = (await staleScope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetDetailsAsync(enrollmentId, CancellationToken.None))!;
        var messages = staleScope.ServiceProvider.GetRequiredService<IMessageRepository>();
        var message = (await messages.FindOutgoingAsync(enrollmentId, invitation ? MessageKind.Invitation : MessageKind.Initial, CancellationToken.None))!;
        var deliveryBefore = message.Delivery;
        await client.SetApprovalSettingsAsync(campaign, new { autoApproveCandidates = false, autoApproveInterviewInvitations = false });
        await app.ClearSendDelayAsync(campaign);

        // Act
        var claimed = await messages.TryClaimDeliveryAsync(enrollment, message, DateTimeOffset.UtcNow, 1, 50, CancellationToken.None);
        await messages.ReloadAsync(message, CancellationToken.None);

        // Assert
        Assert.Equal(DeliveryStatus.Pending, deliveryBefore);
        Assert.False(claimed);
        Assert.Equal(DeliveryStatus.Pending, message.Delivery);
        Assert.Equal(invitation ? 1 : 0, app.LinkedIn.Sent.Count);
    }

    private static async Task<(Guid Campaign, Guid Enrollment)> PrepareInvitationAsync(HttpClient client)
    {
        var pair = await InterestedAsync(client, true);
        await SendInvitationAsync(client, pair.Enrollment);

        return pair;
    }

    private static async Task<(Guid Campaign, Guid Enrollment)> PrepareIntroductionAsync(TestApi app, HttpClient client)
    {
        var pair = await SetupAsync(client);
        await ScreenProfileAsync(client, pair.Enrollment);
        await InDatabaseAsync(
            app,
            db => db.Campaigns.Where(x => x.Id == pair.Campaign)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextOutboundAt, DateTimeOffset.UtcNow.AddMinutes(10))));
        await SendIntroductionAsync(client, pair.Enrollment);

        return pair;
    }

    private static Task AddSentIntroductionsAsync(TestApi app, Guid campaign, int count)
    {
        return InDatabaseAsync(
            app,
            async db =>
            {
                for (var i = 0; i < count; i++)
                {
                    var candidateId = Guid.NewGuid();
                    db.Candidates.Add(new Candidate { Id = candidateId, ExternalId = candidateId.ToString(), ProfileUrl = "https://www.linkedin.com/in/" + candidateId });
                    var enrollment = new Enrollment { CampaignId = campaign, CandidateId = candidateId };
                    db.Enrollments.Add(enrollment);
                    db.Messages.Add(new Message { EnrollmentId = enrollment.Id, Kind = MessageKind.Initial, Delivery = DeliveryStatus.Sent, AttemptedAt = DateTimeOffset.UtcNow });
                }

                await db.SaveChangesAsync();
            });
    }
}