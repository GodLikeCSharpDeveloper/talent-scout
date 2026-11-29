using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;

namespace TalentScout.Api.Tests.Integrations.LinkedIn.Providers.Unipile.Adapters;

public sealed class UnipileLinkedInGatewayTests
{
    [Fact]
    public async Task Search_with_test_profile_override_resolves_the_stable_ID_without_searching()
    {
        // Arrange
        var calls = new ProviderCalls();
        await using var provider = await StartProviderAsync(calls);
        using var http = provider.CreateUnipileHttpClient();
        var gateway = CreateGateway(http, "friend-public-id");

        // Act
        var result = await gateway.SearchAsync(new ProfileSearch("any query", ["any-location"], 10, null), CancellationToken.None);

        // Assert
        Assert.Equal("ACo-canonical-id", Assert.Single(result.Profiles).ExternalId);
        Assert.Null(result.NextCursor);
        Assert.Equal(0, calls.Search);
        Assert.Equal(1, calls.Profile);
        Assert.Equal(0, calls.Send);
    }

    [Fact]
    public async Task Search_without_test_profile_override_uses_the_provider_search()
    {
        // Arrange
        var calls = new ProviderCalls();
        await using var provider = await StartProviderAsync(calls);
        using var http = provider.CreateUnipileHttpClient();
        var gateway = CreateGateway(http, "");

        // Act
        var result = await gateway.SearchAsync(new ProfileSearch("any query", ["any-location"], 10, null), CancellationToken.None);

        // Assert
        Assert.Equal("normal-result", Assert.Single(result.Profiles).ExternalId);
        Assert.Equal("next-page", result.NextCursor);
        Assert.Equal(1, calls.Search);
        Assert.Equal(0, calls.Profile);
        Assert.Equal(0, calls.Send);
    }

    [Theory]
    [InlineData("friend-public-id")]
    [InlineData("")]
    public async Task Send_delivers_the_message_through_the_provider_regardless_of_the_test_profile_override(string testProfileIdentifier)
    {
        // Arrange
        var calls = new ProviderCalls();
        await using var provider = await StartProviderAsync(calls);
        using var http = provider.CreateUnipileHttpClient();
        var gateway = CreateGateway(http, testProfileIdentifier);

        // Act
        var sent = await gateway.SendAsync(new OutgoingMessage("ACo-canonical-id", "Synthetic test message", "test-key"), CancellationToken.None);

        // Assert
        Assert.Equal("unipile:account:sent-message", sent.ExternalId);
        Assert.Equal(1, calls.Send);
    }

    private static Task<FakeProviderServer> StartProviderAsync(ProviderCalls calls)
    {
        return FakeProviderServer.StartAsync(app =>
        {
            app.MapGet(
                "/api/v1/users/friend-public-id",
                () =>
                {
                    calls.Profile++;

                    return Results.Json(new { provider_id = "ACo-canonical-id" });
                });
            app.MapPost(
                "/api/v1/linkedin/search",
                () =>
                {
                    calls.Search++;

                    return Results.Json(new { items = new[] { new { id = "normal-result" } }, cursor = "next-page" });
                });
            app.MapPost(
                "/api/v1/chats",
                () =>
                {
                    calls.Send++;

                    return Results.Json(new { message_id = "sent-message", chat_id = "chat" });
                });
        });
    }

    private static UnipileLinkedInGateway CreateGateway(HttpClient http, string testProfileIdentifier)
    {
        var transport = new UnipileHttpClient(http);

        return new UnipileLinkedInGateway(
            new TestAccountContext("account"),
            new UnipileSearchApi(transport),
            new UnipileMessagingApi(transport),
            Options.Create(new UnipileLinkedInOptions { TestProfileIdentifier = testProfileIdentifier }),
            new UnipileProfilesApi(transport));
    }

    private sealed class ProviderCalls
    {
        public int Search { get; set; }
        public int Profile { get; set; }
        public int Send { get; set; }
    }
}