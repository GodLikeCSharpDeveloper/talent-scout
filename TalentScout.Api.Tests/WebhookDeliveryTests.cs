using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using Xunit;

namespace TalentScout.Api.Tests;

public sealed partial class RecruitmentTests
{
    private const string WebhookSecret = "test-webhook-secret-32-characters-only";

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task Authenticated_JSON_webhooks_accept_Unipile_content_types_and_deduplicate(string contentType)
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        var messageId = Guid.NewGuid().ToString();
        var body = JsonSerializer.Serialize(
            new
            {
                @event = "message_received", account_id = "test-account", account_type = "LINKEDIN",
                account_info = new { user_id = "own-provider-id" },
                sender = new { attendee_provider_id = "friend-provider-id" },
                chat_id = "test-chat", message_id = messageId, message = "Synthetic test reply",
                timestamp = DateTimeOffset.UtcNow, is_sender = false, is_group = false, is_event = false,
                attachments = Array.Empty<object>()
            });
        for (var i = 0; i < 2; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/unipile")
            {
                Content = new StringContent(body, Encoding.UTF8, contentType)
            };
            request.Headers.Add("X-Unipile-Secret", WebhookSecret);
            (await client.SendAsync(request)).EnsureSuccessStatusCode();
        }

        using var scope = app.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<AppDbContext>().LinkedInWebhookEvents
            .Where(x => x.ExternalMessageId == "unipile:test-account:" + messageId).ToListAsync();
        Assert.Equal("Synthetic test reply", Assert.Single(rows).Content);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task Accepted_connection_webhook_uses_the_same_endpoint(string contentType)
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        var recipient = Guid.NewGuid().ToString();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.LinkedInConversations.Add(new LinkedInConversation { EnrollmentId = enrollment, AccountId = "test-account", RecipientId = recipient });
            await db.SaveChangesAsync();
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/unipile")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(
                    new
                    {
                        @event = "new_relation", account_id = "test-account", account_type = "LINKEDIN", user_provider_id = recipient
                    }),
                Encoding.UTF8,
                contentType)
        };
        request.Headers.Add("X-Unipile-Secret", WebhookSecret);
        (await client.SendAsync(request)).EnsureSuccessStatusCode();
        using var check = app.Services.CreateScope();
        Assert.True(
            await check.ServiceProvider.GetRequiredService<AppDbContext>().LinkedInWebhookEvents
                .AnyAsync(x => x.SenderId == recipient && x.EventType == "new_relation"));
    }

    [Theory]
    [InlineData(null, "{}", HttpStatusCode.Unauthorized)]
    [InlineData("wrong-secret", "{}", HttpStatusCode.Unauthorized)]
    [InlineData(WebhookSecret, "not-json", HttpStatusCode.BadRequest)]
    [InlineData(WebhookSecret, "null", HttpStatusCode.BadRequest)]
    public async Task Compatibility_does_not_bypass_authentication_or_accept_malformed_JSON(string? secret, string body, HttpStatusCode expected)
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/unipile")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded")
        };
        if (secret is not null)
            request.Headers.Add("X-Unipile-Secret", secret);
        Assert.Equal(expected, (await client.SendAsync(request)).StatusCode);
    }
}