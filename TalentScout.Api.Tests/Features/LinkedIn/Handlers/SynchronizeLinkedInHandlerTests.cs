using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Tests.Features.LinkedIn.Handlers;

public sealed class SynchronizeLinkedInHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Synchronization_uses_stored_conversation_account_when_campaign_is_unassigned_and_multiple_accounts_exist()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await client.SynchronizeAsync(enrollment);
        var additional = new IntegrationConnection { Provider = IntegrationProvider.LinkedIn, ExternalId = "another-" + Guid.NewGuid(), Name = "Another sender" };
        await InDatabaseAsync(
            app,
            async db =>
            {
                db.IntegrationConnections.Add(additional);
                await db.SaveChangesAsync();
                await db.Campaigns.Where(x => x.Id == campaign).ExecuteUpdateAsync(s => s.SetProperty(x => x.LinkedInConnectionId, (Guid?)null));
            });
        try
        {
            // Act
            var result = await client.SynchronizeAsync(enrollment);

            // Assert
            Assert.Equal(TestConstants.LinkedInAccountId, result["accountId"]!.ToString());
        }
        finally
        {
            await InDatabaseAsync(app, db => db.IntegrationConnections.Where(x => x.Id == additional.Id).ExecuteDeleteAsync());
        }
    }

    [Fact]
    public async Task Synchronization_schedules_the_next_run_ten_minutes_later()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client, false);
        await ScreenProfileAsync(client, enrollment);
        app.LinkedIn.SyncSnapshot = new LinkedInSyncSnapshot(
            new LinkedInContactStatus(true, true, false),
            new LinkedInChat(TestConstants.LinkedInAccountId, "scheduled-chat-" + Guid.NewGuid(), "provider-scheduled", null),
            [new LinkedInSyncMessage("scheduled-" + Guid.NewGuid(), "Old discussion", DateTimeOffset.UtcNow.AddYears(-1), true)]);
        var before = DateTimeOffset.UtcNow;

        // Act
        await client.SynchronizeAsync(enrollment);

        // Assert
        var conversation = await InDatabaseAsync(app, db => db.LinkedInConversations.SingleAsync(x => x.EnrollmentId == enrollment));
        Assert.InRange(conversation.NextSynchronizationAt!.Value, before.AddMinutes(10), DateTimeOffset.UtcNow.AddMinutes(10));
        var due = await InScopeAsync(
            app,
            services => services.GetRequiredService<ILinkedInConversationRepository>()
                .GetSynchronizationIdsAsync(TestConstants.LinkedInAccountId, 10000, CancellationToken.None));
        Assert.DoesNotContain(enrollment, due);
    }
}