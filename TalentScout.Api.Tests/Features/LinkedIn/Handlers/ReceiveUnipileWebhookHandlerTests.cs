using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TalentScout.Api.Shared;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Tests.Features.LinkedIn.Handlers;

public sealed class ReceiveUnipileWebhookHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Ready_account_status_does_not_clear_the_invitation_quota()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await BlockInvitationsAsync(account);

        // Act
        await SendAccountStatusAsync(client, "OK");

        // Assert
        Assert.Equal(LinkedInRestrictionScope.Invitations, (await account.Health.GetAsync(CancellationToken.None))!.Scope);
    }

    [Fact]
    public async Task Unavailable_account_status_blocks_every_operation()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await BlockInvitationsAsync(account);
        try
        {
            // Act
            await SendAccountStatusAsync(client, "CREDENTIALS");

            // Assert
            Assert.Equal(LinkedInRestrictionScope.Account, (await account.Health.GetAsync(CancellationToken.None))!.Scope);
            await Assert.ThrowsAsync<ApiException>(() => account.Health.GuardAsync(LinkedInRestrictionScope.Messages, CancellationToken.None));
        }
        finally
        {
            await SendAccountStatusAsync(client, "OK");
        }
    }

    [Fact]
    public async Task Reconnected_account_status_clears_the_disconnection()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await BlockInvitationsAsync(account);
        await SendAccountStatusAsync(client, "CREDENTIALS");

        // Act
        await SendAccountStatusAsync(client, "OK");

        // Assert
        Assert.Null(await account.Health.GetAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task Received_message_is_stored_once_for_each_supported_content_type(string contentType)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var messageId = Guid.NewGuid().ToString();
        var body = JsonSerializer.Serialize(
            new
            {
                @event = "message_received", account_id = TestConstants.LinkedInAccountId, account_type = "LINKEDIN",
                account_info = new { user_id = "own-provider-id" },
                sender = new { attendee_provider_id = "friend-provider-id" },
                chat_id = "test-chat", message_id = messageId, message = "Synthetic test reply",
                timestamp = DateTimeOffset.UtcNow, is_sender = false, is_group = false, is_event = false,
                attachments = Array.Empty<object>()
            });

        // Act
        await SendAsync(client, body, contentType);
        await SendAsync(client, body, contentType);

        // Assert
        var rows = await InDatabaseAsync(
            app,
            db => db.LinkedInWebhookEvents
                .Where(x => x.ExternalMessageId == $"unipile:{TestConstants.LinkedInAccountId}:{messageId}").ToListAsync());
        Assert.Equal("Synthetic test reply", Assert.Single(rows).Content);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task Accepted_connection_is_stored_for_a_known_recipient(string contentType)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        var recipient = Guid.NewGuid().ToString();
        await InDatabaseAsync(
            app,
            async db =>
            {
                db.LinkedInConversations.Add(new LinkedInConversation { EnrollmentId = enrollment, AccountId = TestConstants.LinkedInAccountId, RecipientId = recipient });
                await db.SaveChangesAsync();
            });
        var body = JsonSerializer.Serialize(new { @event = "new_relation", account_id = TestConstants.LinkedInAccountId, account_type = "LINKEDIN", user_provider_id = recipient });

        // Act
        await SendAsync(client, body, contentType);

        // Assert
        Assert.True(await InDatabaseAsync(app, db => db.LinkedInWebhookEvents.AnyAsync(x => x.SenderId == recipient && x.EventType == "new_relation")));
    }

    [Fact]
    public async Task Account_status_event_does_not_reconnect_an_account_the_user_disconnected()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var connection = await app.AddConnectionAsync(DatabaseDefaults.LegacyOwner, IntegrationProvider.LinkedIn, IntegrationStatus.Disconnected);
        var body = JsonSerializer.Serialize(new { AccountStatus = new { account_id = connection.ExternalId, account_type = "LINKEDIN", message = "OK" } });

        // Act
        await SendAsync(client, body, "application/json");

        // Assert
        Assert.Equal(IntegrationStatus.Disconnected, (await app.FindConnectionAsync(connection.Id)).Status);
    }

    private static Task BlockInvitationsAsync(LinkedInAccountScope account)
    {
        return account.Health.BlockAsync(LinkedInRestrictionScope.Invitations, "quota", "Invitation limit", DateTimeOffset.UtcNow.AddHours(1), CancellationToken.None);
    }

    private static Task SendAccountStatusAsync(HttpClient client, string status)
    {
        return SendAsync(client, JsonSerializer.Serialize(new { AccountStatus = new { account_id = TestConstants.LinkedInAccountId, account_type = "LINKEDIN", message = status } }), "application/json");
    }

    private static async Task SendAsync(HttpClient client, string body, string contentType)
    {
        using var request = UnipileWebhookRequest(body, contentType);
        (await client.SendAsync(request)).EnsureSuccessStatusCode();
    }
}