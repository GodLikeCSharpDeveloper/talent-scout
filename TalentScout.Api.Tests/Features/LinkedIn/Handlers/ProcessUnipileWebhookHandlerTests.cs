using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.LinkedIn.Handlers;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.LinkedIn.Handlers;

public sealed class ProcessUnipileWebhookHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Reply_to_connection_note_is_processed()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var enrollment = await InvitedAsync(app, client);
        var item = await AddEarlyReplyAsync(app, enrollment);

        // Act
        await ProcessAsync(app, item);

        // Assert
        var processed = await InDatabaseAsync(app, db => db.LinkedInWebhookEvents.AsNoTracking().SingleAsync(x => x.Id == item));
        Assert.NotNull(processed.ProcessedAt);
    }

    [Fact]
    public async Task Reply_to_connection_note_is_analyzed_without_sending_a_duplicate_introduction()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var enrollment = await InvitedAsync(app, client);
        await ProcessAsync(app, await AddEarlyReplyAsync(app, enrollment));

        // Act
        await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal("Interested", await GetStatusAsync(client, enrollment));
        Assert.Empty(app.LinkedIn.Sent);
        Assert.Single(app.LinkedIn.Invitations);
    }

    private static async Task<Guid> InvitedAsync(TestApi app, HttpClient client)
    {
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await AdvanceAsync(app, enrollment);

        return enrollment;
    }

    private static Task<Guid> AddEarlyReplyAsync(TestApi app, Guid enrollment)
    {
        return InDatabaseAsync(
            app,
            async db =>
            {
                var conversation = await db.LinkedInConversations.SingleAsync(x => x.EnrollmentId == enrollment);
                var chat = "early-reply-chat-" + Guid.NewGuid();
                app.LinkedIn.Chat = new LinkedInChat(TestConstants.LinkedInAccountId, chat, "provider-chat", conversation.RecipientId);
                var item = new LinkedInWebhookEvent
                {
                    AccountId = TestConstants.LinkedInAccountId, ChatId = chat, SenderId = conversation.RecipientId,
                    ExternalMessageId = Guid.NewGuid().ToString(), Content = "Yes, tell me more about this role.", OccurredAt = DateTimeOffset.UtcNow
                };
                db.LinkedInWebhookEvents.Add(item);
                await db.SaveChangesAsync();

                return item.Id;
            });
    }

    private static Task ProcessAsync(TestApi app, Guid item)
    {
        return InScopeAsync(app, services => services.GetRequiredService<ProcessUnipileWebhookHandler>().HandleAsync(item, CancellationToken.None));
    }
}