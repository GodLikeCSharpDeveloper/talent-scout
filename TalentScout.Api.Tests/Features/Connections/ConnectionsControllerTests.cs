using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Shared;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Connections;

public sealed class ConnectionsControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("https://evil.invalid/connections-complete")]
    [InlineData(ExtensionReturn + "?redirect=https://evil.invalid")]
    [InlineData(TestConstants.ExtensionOrigin + "/elsewhere")]
    public async Task Connect_rejects_return_urls_outside_the_extension_completion_page(string returnUrl)
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);

        // Act
        var response = await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task LinkedIn_connect_returns_the_hosted_auth_url_and_sends_the_ticket_to_Unipile()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);

        // Act
        var begin = await JsonAsync(await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn }));

        // Assert
        Assert.Equal(FakeUnipileHostedAuth.LoginUrl, begin["url"]!.ToString());
        Assert.True(unipile.LastLink.TryGetProperty("expiresOn", out _));
        Assert.False(unipile.LastLink.TryGetProperty("expires_on", out _));
        Assert.Equal(unipile.LastTicket, unipile.LastLink.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Connections_require_authentication()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var response = await anonymous.GetAsync("/api/connections");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unipile_callback_with_an_unknown_ticket_is_rejected()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);
        var ticket = await StartLinkedInAsync(client, unipile);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var response = await anonymous.PostAsJsonAsync(
            "/api/connections/callback/unipile?ticket=" + new string('a', 43),
            new { status = "CREATION_SUCCESS", account_id = NewAccountId(), name = ticket });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unipile_callback_whose_name_does_not_match_the_ticket_is_rejected()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);
        var ticket = await StartLinkedInAsync(client, unipile);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var response = await anonymous.PostAsJsonAsync(
            unipile.LastCallback,
            new { status = "CREATION_SUCCESS", account_id = NewAccountId(), name = "wrong" });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("&key=guessed")]
    public async Task Unipile_callback_without_the_key_known_only_to_Unipile_is_rejected(string suffix)
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        var begin = await JsonAsync(await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn }));
        var ticket = begin["flowState"]!.ToString();
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var response = await anonymous.PostAsJsonAsync(
            "/api/connections/callback/unipile?ticket=" + ticket + suffix,
            new { status = "CREATION_SUCCESS", account_id = NewAccountId(), name = ticket });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(await InDatabaseAsync(app, db => db.IntegrationConnections.AnyAsync(x => x.OwnerId == user.Id)));
    }

    [Fact]
    public async Task Connection_of_another_workspace_is_hidden_and_cannot_be_disconnected()
    {
        // Arrange
        await using var app = CreateApi();
        var (user, _) = await SignInAsync(app, "Owner");
        var connection = await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");

        // Act
        var listing = await stranger.GetStringAsync("/api/connections");
        var disconnect = await stranger.PostAsJsonAsync($"/api/connections/{connection.Id}/disconnect", new { });

        // Assert
        Assert.DoesNotContain(connection.Id.ToString(), listing);
        await disconnect.AssertHiddenAsync();
        Assert.Equal(IntegrationStatus.Connected, (await app.FindConnectionAsync(connection.Id)).Status);
    }

    [Fact]
    public async Task Unipile_callback_for_an_account_that_is_not_LinkedIn_is_rejected()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);
        var ticket = await StartLinkedInAsync(client, unipile);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var response = await anonymous.PostAsJsonAsync(
            unipile.LastCallback,
            new { status = "CREATION_SUCCESS", account_id = FakeUnipileHostedAuth.NonLinkedInAccountId, name = ticket });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Completion_page_refreshes_until_the_Unipile_callback_arrives()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);
        var ticket = await StartLinkedInAsync(client, unipile);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var pending = await anonymous.GetAsync("/api/connections/complete?ticket=" + ticket);

        // Assert
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
        Assert.Equal("2", pending.Headers.GetValues("Refresh").Single());
    }

    [Fact]
    public async Task Repeated_Unipile_callback_stores_the_verified_account_once_and_redirects_as_connected()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        var ticket = await StartLinkedInAsync(client, unipile);
        var accountId = NewAccountId();
        using var anonymous = app.CreateAnonymousClient();

        // Act
        for (var i = 0; i < 2; i++)
        {
            (await anonymous.PostAsJsonAsync(
                unipile.LastCallback,
                new { status = "CREATION_SUCCESS", account_id = accountId, name = ticket })).EnsureSuccessStatusCode();
        }

        var completed = await anonymous.GetAsync("/api/connections/complete?ticket=" + ticket);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        Assert.StartsWith(ExtensionReturn + "?", completed.Headers.Location!.AbsoluteUri);
        Assert.Equal("connected", QueryHelpers.ParseQuery(completed.Headers.Location.Query)["status"].ToString());
        var connection = Assert.Single(await InDatabaseAsync(app, db => db.IntegrationConnections.Where(x => x.OwnerId == user.Id).ToListAsync()));
        Assert.Equal(accountId, connection.ExternalId);
        Assert.Equal(FakeUnipileHostedAuth.AccountName, connection.Name);
        Assert.Equal(IntegrationStatus.Connected, connection.Status);
    }

    [Fact]
    public async Task Calendly_callback_link_can_be_used_only_once()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);
        var begin = await JsonAsync(await client.PostAsJsonAsync("/api/connections/Calendly/connect", new { returnUrl = ExtensionReturn }));
        var state = QueryHelpers.ParseQuery(new Uri(begin["url"]!.ToString()).Query)["state"].ToString();
        var callback = "/api/connections/callback/calendly?state=" + state + "&code=test-code";
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var completed = await anonymous.GetAsync(callback);
        var reused = await anonymous.GetAsync(callback);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        Assert.StartsWith(ExtensionReturn + "?", completed.Headers.Location!.AbsoluteUri);
        var completion = QueryHelpers.ParseQuery(completed.Headers.Location.Query);
        Assert.Equal(state, completion["state"].ToString());
        Assert.Equal("connected", completion["status"].ToString());
        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
    }

    [Fact]
    public async Task Connection_list_does_not_expose_tokens()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);
        var protectedToken = await InScopeAsync(app, services => Task.FromResult(services.GetRequiredService<CalendlySession>().Protect("access-first")));
        await app.AddConnectionAsync(user.Id, IntegrationProvider.Calendly, configure: x => x.ProtectedAccessToken = protectedToken);

        // Act
        var listing = await client.GetStringAsync("/api/connections");

        // Assert
        Assert.Contains("Calendly account", listing);
        Assert.DoesNotContain("protectedAccessToken", listing, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("access-first", listing);
        Assert.DoesNotContain(protectedToken, listing);
    }

    [Fact]
    public async Task Disconnected_account_can_no_longer_be_selected_for_a_campaign()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        var connection = await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);

        // Act
        (await client.PostAsJsonAsync($"/api/connections/{connection.Id}/disconnect", new { })).EnsureSuccessStatusCode();

        // Assert
        Assert.Equal(IntegrationStatus.Disconnected, (await app.FindConnectionAsync(connection.Id)).Status);
        await Assert.ThrowsAsync<ApiException>(() => InScopeAsync(
            app,
            services => services.GetRequiredService<LinkedInAccountContext>().SelectCampaignAsync(new Campaign { OwnerId = user.Id, LinkedInConnectionId = connection.Id }, CancellationToken.None)));
    }

    private static async Task<string> StartLinkedInAsync(HttpClient client, FakeUnipileHostedAuth unipile)
    {
        (await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn })).EnsureSuccessStatusCode();

        return unipile.LastTicket;
    }

    private static string NewAccountId()
    {
        return "connected-" + Guid.NewGuid().ToString("N");
    }
}