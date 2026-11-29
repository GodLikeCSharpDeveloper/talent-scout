using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;

namespace TalentScout.Api.Tests.Integrations.LinkedIn.Providers.Unipile.Adapters;

public sealed class UnipileSynchronizationAdapterTests
{
    [Fact]
    public async Task Read_follows_invitation_pagination_and_parses_message_flags()
    {
        // Arrange
        var invitationAccountIds = new List<string>();
        await using var provider = await FakeProviderServer.StartAsync(app =>
        {
            app.MapGet(
                "/api/v1/users/invite/sent",
                (HttpRequest request) =>
                {
                    invitationAccountIds.Add(request.Query["account_id"].ToString());

                    return request.Query["cursor"] == "second"
                        ? Results.Json(new { items = new[] { new { id = "invitation", invited_user_id = "recipient", invitation_text = "Let's connect" } }, cursor = (string?)null })
                        : Results.Json(new { items = Array.Empty<object>(), cursor = "second" });
                });
            app.MapGet("/api/v1/chat_attendees/recipient/chats", () => Results.Json(new { items = new[] { new { id = "chat", account_id = "account" } }, cursor = (string?)null }));
            app.MapGet("/api/v1/chats/chat", () => Results.Json(new { id = "chat", account_id = "account", provider_id = "provider-chat", attendee_provider_id = "recipient" }));
            app.MapGet(
                "/api/v1/chats/chat/messages",
                () => Results.Json(
                    new
                    {
                        items = new[]
                        {
                            new { id = "message", chat_id = "chat", account_id = "account", text = "Manual message", timestamp = "2026-11-26T20:13:17Z", is_sender = 1, edited = 1, deleted = 0 }
                        },
                        cursor = (string?)null
                    }));
        });
        using var http = provider.CreateUnipileHttpClient();
        var transport = new UnipileHttpClient(http);
        var messaging = new UnipileMessagingApi(transport);
        var account = new TestAccountContext("account");
        var adapter = new UnipileSynchronizationAdapter(
            account,
            new UnipileProfilesApi(transport),
            messaging,
            new NotConnectedContacts(),
            new UnipileConversationsAdapter(account, messaging));

        // Act
        var result = await adapter.ReadAsync("recipient", null, CancellationToken.None);

        // Assert
        Assert.Equal(["account", "account"], invitationAccountIds);
        Assert.True(result.Contact.InvitationPending);
        Assert.Equal("invitation", result.PendingInvitationId);
        Assert.Equal("Let's connect", result.InvitationNote);
        var message = Assert.Single(result.Messages);
        Assert.True(message.IsOutgoing);
        Assert.True(message.IsEdited);
        Assert.False(message.IsDeleted);
        Assert.Equal("unipile:account:message", message.ExternalId);
    }

    private sealed class NotConnectedContacts : ILinkedInContacts
    {
        public Task<LinkedInContactStatus> GetStatusAsync(string recipientId, CancellationToken ct)
        {
            return Task.FromResult(new LinkedInContactStatus(false, false, false));
        }

        public Task<string> SendInvitationAsync(string recipientId, string? note, CancellationToken ct)
        {
            throw new InvalidOperationException("Read synchronization must not send invitations.");
        }
    }
}