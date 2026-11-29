using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Connections;

public sealed class ConnectionStoreTests(DatabaseFixture database) : ApiTestBase(database)
{
    private const string SingleConnectionMessage = "This service is already connected. Disconnect the current account before connecting another one.";

    [Theory]
    [InlineData(IntegrationStatus.Connected)]
    [InlineData(IntegrationStatus.NeedsReconnect)]
    [InlineData(IntegrationStatus.WebhookError)]
    public async Task Connecting_a_service_that_already_has_an_active_account_is_rejected(IntegrationStatus status)
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn, status);

        // Act
        var response = await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(SingleConnectionMessage, (await response.ReadProblemAsync())["detail"]!.ToString());
    }

    [Fact]
    public async Task Legacy_API_key_owner_with_seeded_accounts_cannot_connect_another_account()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        using var client = await app.StartAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(SingleConnectionMessage, (await response.ReadProblemAsync())["detail"]!.ToString());
    }

    [Fact]
    public async Task Connecting_after_the_previous_account_was_disconnected_is_allowed()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn, IntegrationStatus.Disconnected);

        // Act
        var response = await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn });

        // Assert
        Assert.Equal(FakeUnipileHostedAuth.LoginUrl, (await JsonAsync(response))["url"]!.ToString());
    }

    [Fact]
    public async Task Reconnecting_an_account_that_is_still_connected_is_rejected()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        var connection = await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);

        // Act
        var response = await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn, reconnectId = connection.Id });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("This account is already connected.", (await response.ReadProblemAsync())["detail"]!.ToString());
    }

    [Fact]
    public async Task Reconnecting_an_account_that_needs_reconnect_restores_the_same_connection()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        var connection = await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn, IntegrationStatus.NeedsReconnect);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        (await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn, reconnectId = connection.Id })).EnsureSuccessStatusCode();
        (await anonymous.PostAsJsonAsync(
            "/api/connections/callback/unipile?ticket=" + unipile.LastTicket,
            new { status = "RECONNECTED", account_id = connection.ExternalId, name = unipile.LastTicket })).EnsureSuccessStatusCode();

        // Assert
        Assert.Equal("reconnect", unipile.LastLink.GetProperty("type").GetString());
        Assert.Equal(connection.ExternalId, unipile.LastLink.GetProperty("reconnect_account").GetString());
        var connections = await InDatabaseAsync(app, db => db.IntegrationConnections.Where(x => x.OwnerId == user.Id).ToListAsync());
        var restored = Assert.Single(connections);
        Assert.Equal(connection.Id, restored.Id);
        Assert.Equal(IntegrationStatus.Connected, restored.Status);
    }

    [Fact]
    public async Task Second_pending_login_completed_with_another_account_finishes_with_an_error()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        using var anonymous = app.CreateAnonymousClient();
        (await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn })).EnsureSuccessStatusCode();
        var firstTicket = unipile.LastTicket;
        (await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn })).EnsureSuccessStatusCode();
        var secondTicket = unipile.LastTicket;
        var firstAccount = "first-" + Guid.NewGuid().ToString("N");
        (await anonymous.PostAsJsonAsync(
            "/api/connections/callback/unipile?ticket=" + firstTicket,
            new { status = "CREATION_SUCCESS", account_id = firstAccount, name = firstTicket })).EnsureSuccessStatusCode();

        // Act
        (await anonymous.PostAsJsonAsync(
            "/api/connections/callback/unipile?ticket=" + secondTicket,
            new { status = "CREATION_SUCCESS", account_id = "second-" + Guid.NewGuid().ToString("N"), name = secondTicket })).EnsureSuccessStatusCode();
        var completed = await anonymous.GetAsync("/api/connections/complete?ticket=" + secondTicket);

        // Assert
        var result = QueryHelpers.ParseQuery(completed.Headers.Location!.Query);
        Assert.Equal("error", result["status"].ToString());
        Assert.Equal(SingleConnectionMessage, result["message"].ToString());
        var connections = await InDatabaseAsync(app, db => db.IntegrationConnections.Where(x => x.OwnerId == user.Id).ToListAsync());
        Assert.Equal(firstAccount, Assert.Single(connections).ExternalId);
    }

    [Fact]
    public async Task Unipile_callback_for_an_account_owned_by_another_workspace_finishes_with_an_error()
    {
        // Arrange
        await using var unipile = await FakeUnipileHostedAuth.StartAsync();
        await using var app = CreateApi(unipile.Configure);
        await app.StartAsync();
        var otherUser = await app.AddUserAsync("Other recruiter");
        var foreign = await app.AddConnectionAsync(otherUser.Id, IntegrationProvider.LinkedIn);
        var (user, client) = await SignInAsync(app);
        using var anonymous = app.CreateAnonymousClient();
        (await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn })).EnsureSuccessStatusCode();
        var ticket = unipile.LastTicket;

        // Act
        (await anonymous.PostAsJsonAsync(
            "/api/connections/callback/unipile?ticket=" + ticket,
            new { status = "CREATION_SUCCESS", account_id = foreign.ExternalId, name = ticket })).EnsureSuccessStatusCode();
        var completed = await anonymous.GetAsync("/api/connections/complete?ticket=" + ticket);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        var result = QueryHelpers.ParseQuery(completed.Headers.Location!.Query);
        Assert.Equal("error", result["status"].ToString());
        Assert.Contains("another TalentScout workspace", result["message"].ToString());
        Assert.False(await InDatabaseAsync(app, db => db.IntegrationConnections.AnyAsync(x => x.OwnerId == user.Id)));
    }
}