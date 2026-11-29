using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using TalentScout.Api.Features.Connections;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Connections;

public sealed class CalendlyConnectionFlowTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Authorization_url_requests_an_S256_challenge_and_the_webhook_scope()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var client = await SignInWithLinkedInAsync(app);

        // Act
        var query = await StartAsync(client);

        // Assert
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.Contains("webhooks:read", query["scope"].ToString());
    }

    [Fact]
    public async Task Callback_exchanges_the_code_with_the_verifier_matching_the_challenge()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var client = await SignInWithLinkedInAsync(app);
        var query = await StartAsync(client);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var completed = await anonymous.GetAsync(Callback(query));

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        Assert.Equal(query["code_challenge"].ToString(), WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(calendly.CodeVerifier!))));
    }

    [Fact]
    public async Task Callback_stores_protected_tokens_and_registers_the_booking_webhook_once()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var client = await SignInWithLinkedInAsync(app);
        var query = await StartAsync(client);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var completed = await anonymous.GetAsync(Callback(query));

        // Assert
        Assert.Equal("connected", QueryHelpers.ParseQuery(completed.Headers.Location!.Query)["status"].ToString());
        var connection = await InDatabaseAsync(app, db => db.IntegrationConnections.SingleAsync(x => x.ExternalId == calendly.UserUri));
        Assert.Equal(IntegrationStatus.Connected, connection.Status);
        Assert.Equal("https://calendly.com/recruiter", connection.SchedulingUrl);
        Assert.DoesNotContain(FakeCalendlyOAuthProvider.FirstAccessToken, connection.ProtectedAccessToken!);
        Assert.DoesNotContain(FakeCalendlyOAuthProvider.FirstRefreshToken, connection.ProtectedRefreshToken!);
        var registration = Assert.Single(calendly.WebhookRegistrations);
        Assert.Equal("invitee.created", registration.GetProperty("events")[0].GetString());
        Assert.Equal(calendly.UserUri, registration.GetProperty("user").GetString());
    }

    [Fact]
    public async Task Reconnect_restores_the_original_connection_with_fresh_tokens()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);
        var existing = await app.AddConnectionAsync(user.Id, IntegrationProvider.Calendly, IntegrationStatus.NeedsReconnect, calendly.UserUri);
        var query = await StartAsync(client, existing.Id);
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var completed = await anonymous.GetAsync(Callback(query));

        // Assert
        Assert.Equal("connected", QueryHelpers.ParseQuery(completed.Headers.Location!.Query)["status"].ToString());
        var connection = await app.FindConnectionAsync(existing.Id);
        Assert.Equal(IntegrationStatus.Connected, connection.Status);
        Assert.Equal(FakeCalendlyOAuthProvider.FirstAccessToken, await InScopeAsync(app, services => AccessTokenAsync(services, existing.Id)));
    }

    [Fact]
    public async Task Webhook_registration_failure_redirects_with_the_provider_error_and_marks_the_connection()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var client = await SignInWithLinkedInAsync(app);
        var query = await StartAsync(client);
        calendly.DenyWebhooks = true;
        using var anonymous = app.CreateAnonymousClient();

        // Act
        var failed = await anonymous.GetAsync(Callback(query));

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, failed.StatusCode);
        var result = QueryHelpers.ParseQuery(failed.Headers.Location!.Query);
        Assert.Equal("error", result["status"].ToString());
        Assert.Contains(FakeCalendlyOAuthProvider.MissingWebhookScope, result["message"].ToString());
        var connection = await InDatabaseAsync(app, db => db.IntegrationConnections.SingleAsync(x => x.ExternalId == calendly.UserUri));
        Assert.Equal(IntegrationStatus.WebhookError, connection.Status);
        Assert.Contains("HTTP 403", connection.LastError);
    }

    private static Task<string> AccessTokenAsync(IServiceProvider services, Guid connectionId)
    {
        var session = services.GetRequiredService<CalendlySession>();
        session.ConnectionId = connectionId;

        return session.GetAccessTokenAsync(CancellationToken.None);
    }

    private static async Task<HttpClient> SignInWithLinkedInAsync(TestApi app)
    {
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);

        return client;
    }

    private static async Task<Dictionary<string, StringValues>> StartAsync(HttpClient client, Guid? reconnectId = null)
    {
        var begin = await JsonAsync(await client.PostAsJsonAsync("/api/connections/Calendly/connect", new { returnUrl = ExtensionReturn, reconnectId }));

        return QueryHelpers.ParseQuery(new Uri(begin["url"]!.ToString()).Query);
    }

    private static string Callback(Dictionary<string, StringValues> query)
    {
        return "/api/connections/callback/calendly?state=" + query["state"] + "&code=test-code";
    }
}