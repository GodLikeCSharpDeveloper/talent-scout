using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using TalentScout.Api.Integrations.Scheduling.Calendly;
using TalentScout.Api.Shared;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using Xunit;

namespace TalentScout.Api.Tests;

public sealed partial class RecruitmentTests
{
    private const string ExtensionReturn = "https://aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.chromiumapp.org/connections-complete";

    [Fact]
    public async Task Hosted_auth_callback_stores_verified_account_once_and_campaign_contexts_do_not_leak()
    {
        var externalId = "connected-" + Guid.NewGuid().ToString("N");
        JsonElement hosted = default;
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var provider = builder.Build();
        provider.MapPost(
            "/api/v1/hosted/accounts/link",
            async (HttpContext context) =>
            {
                hosted = await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body);

                return Results.Json(new { url = "https://account.unipile.com/test-login" });
            });
        provider.MapGet("/api/v1/accounts/{id}", (string id) => Results.Json(new { id, name = "Another recruiter", type = id == "not-linkedin" ? "GOOGLE" : "LINKEDIN" }));
        await provider.StartAsync();
        var address = provider.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        await using var app = new TestApi(
            database.ConnectionString,
            services =>
            {
                services.Configure<ConnectionOptions>(x => x.PublicBaseUrl = "https://api.talentscout.invalid");
                services.AddHttpClient<IUnipileHttpClient, UnipileHttpClient>().ConfigureHttpClient(http => http.BaseAddress = new Uri(address + "/api/v1/"));
            });
        using var client = await app.StartAsync();
        try
        {
            foreach (var invalidReturn in new[] { "https://evil.invalid/connections-complete", ExtensionReturn + "?redirect=https://evil.invalid", ExtensionReturn.Replace("/connections-complete", "/elsewhere") })
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = invalidReturn })).StatusCode);
            var begin = await JsonAsync(await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn }));
            Assert.Equal("https://account.unipile.com/test-login", begin["url"]!.ToString());
            Assert.True(hosted.TryGetProperty("expiresOn", out _));
            Assert.False(hosted.TryGetProperty("expires_on", out _));
            var ticket = QueryHelpers.ParseQuery(new Uri(hosted.GetProperty("notify_url").GetString()!).Query)["ticket"].ToString();
            Assert.Equal(ticket, hosted.GetProperty("name").GetString());
            var callback = "/api/connections/callback/unipile?ticket=" + ticket;
            using var anonymous = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/connections")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/connections/callback/unipile?ticket=" + new string('a', 43), new { status = "CREATION_SUCCESS", account_id = externalId, name = ticket })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(callback, new { status = "CREATION_SUCCESS", account_id = externalId, name = "wrong" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync(callback, new { status = "CREATION_SUCCESS", account_id = "not-linkedin", name = ticket })).StatusCode);
            var pending = await anonymous.GetAsync("/api/connections/complete?ticket=" + ticket);
            Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
            Assert.Equal("2", pending.Headers.GetValues("Refresh").Single());
            for (var i = 0; i < 2; i++)
                (await anonymous.PostAsJsonAsync(callback, new { status = "CREATION_SUCCESS", account_id = externalId, name = ticket })).EnsureSuccessStatusCode();
            var completed = await anonymous.GetAsync("/api/connections/complete?ticket=" + ticket);
            Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
            Assert.StartsWith(ExtensionReturn + "?", completed.Headers.Location!.AbsoluteUri);
            Assert.Equal("connected", QueryHelpers.ParseQuery(completed.Headers.Location.Query)["status"].ToString());
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var connection = await db.IntegrationConnections.SingleAsync(x => x.ExternalId == externalId);
            var defaultId = await db.IntegrationConnections.Where(x => x.ExternalId == "test-account").Select(x => x.Id).SingleAsync();
            using var otherScope = app.Services.CreateScope();
            var first = scope.ServiceProvider.GetRequiredService<LinkedInAccountContext>();
            var second = otherScope.ServiceProvider.GetRequiredService<LinkedInAccountContext>();
            await first.SelectCampaignAsync(new Campaign { LinkedInConnectionId = connection.Id }, default);
            await second.SelectCampaignAsync(new Campaign { LinkedInConnectionId = defaultId }, default);
            Assert.Equal(externalId, await first.GetIdAsync(default));
            Assert.Equal("test-account", await second.GetIdAsync(default));
            var firstHealth = scope.ServiceProvider.GetRequiredService<ILinkedInAccountHealth>();
            await firstHealth.BlockAsync(LinkedInRestrictionScope.Invitations, "test-limit", "Invitation limit", DateTimeOffset.UtcNow.AddHours(1), default);
            Assert.Equal("test-limit", (await firstHealth.GetAsync(default))!.Code);
            Assert.Null(await otherScope.ServiceProvider.GetRequiredService<ILinkedInAccountHealth>().GetAsync(default));
            await first.SelectExternalAsync(externalId, default);
            Assert.Equal(externalId, await first.GetIdAsync(default));
            (await client.PostAsJsonAsync($"/api/connections/{connection.Id}/disconnect", new { })).EnsureSuccessStatusCode();
            using var fresh = app.Services.CreateScope();
            await Assert.ThrowsAsync<ApiException>(() => fresh.ServiceProvider.GetRequiredService<LinkedInAccountContext>()
                .SelectCampaignAsync(new Campaign { LinkedInConnectionId = connection.Id }, default));
        }
        finally
        {
            using var scope = app.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.Where(x => x.ExternalId == externalId).ExecuteDeleteAsync();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().LinkedInAccountRestrictions.Where(x => x.AccountId == externalId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Calendly_oauth_uses_PKCE_protects_tokens_registers_webhook_and_rotates_refresh_once()
    {
        var externalId = "https://api.calendly.com/users/" + Guid.NewGuid();
        var refreshes = 0;
        var webhookCalls = 0;
        var denyRefresh = false;
        var denyWebhooks = false;
        string? verifier = null;
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var provider = builder.Build();
        provider.MapPost(
            "/oauth/token",
            async (HttpContext context) =>
            {
                Assert.StartsWith("Basic ", context.Request.Headers.Authorization.ToString());
                var form = await context.Request.ReadFormAsync();
                if (form["grant_type"] == "authorization_code")
                    verifier = form["code_verifier"];
                else
                {
                    if (denyRefresh)
                        return Results.Json(new { error = "invalid_grant" }, statusCode: 400);

                    Assert.Equal("refresh-first", form["refresh_token"].ToString());
                    Interlocked.Increment(ref refreshes);
                }

                return Results.Json(new { access_token = refreshes == 0 ? "access-first" : "access-second", refresh_token = refreshes == 0 ? "refresh-first" : "refresh-second", expires_in = 7200 });
            });
        provider.MapGet(
            "/users/me",
            (HttpContext context) =>
            {
                Assert.Equal("Bearer access-first", context.Request.Headers.Authorization.ToString());

                return Results.Json(new { resource = new { uri = externalId, current_organization = "https://api.calendly.com/organizations/test", name = "Calendly recruiter", scheduling_url = "https://calendly.com/recruiter" } });
            });
        provider.MapGet(
            "/webhook_subscriptions",
            () => denyWebhooks
                ? Results.Json(new { message = "Missing scope: webhooks:read" }, statusCode: 403)
                : Results.Json(new { collection = Array.Empty<object>(), pagination = new { next_page_token = (string?)null } }));
        provider.MapPost(
            "/webhook_subscriptions",
            async (HttpContext context) =>
            {
                var body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body);
                Assert.Equal("invitee.created", body.GetProperty("events")[0].GetString());
                Assert.Equal(externalId, body.GetProperty("user").GetString());
                webhookCalls++;

                return Results.Json(new { resource = new { uri = "subscription" } }, statusCode: 201);
            });
        await provider.StartAsync();
        var address = provider.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        await using var app = new TestApi(
            database.ConnectionString,
            services =>
            {
                services.Configure<ConnectionOptions>(x =>
                {
                    x.PublicBaseUrl = "https://api.talentscout.invalid";
                    x.CalendlyClientId = "client";
                    x.CalendlyClientSecret = "secret";
                });
                services.AddHttpClient<CalendlyOAuthApi>().ConfigureHttpClient(http => http.BaseAddress = new Uri(address + "/"));
                services.AddHttpClient<ICalendlyApi, CalendlyApi>().ConfigureHttpClient(http => http.BaseAddress = new Uri(address + "/"));
            });
        using var client = await app.StartAsync();
        try
        {
            var begin = await JsonAsync(await client.PostAsJsonAsync("/api/connections/Calendly/connect", new { returnUrl = ExtensionReturn }));
            var query = QueryHelpers.ParseQuery(new Uri(begin["url"]!.ToString()).Query);
            Assert.Equal("S256", query["code_challenge_method"].ToString());
            var callback = "/api/connections/callback/calendly?state=" + query["state"] + "&code=test-code";
            using var anonymous = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            Assert.Contains("webhooks:read", query["scope"].ToString());
            var completed = await anonymous.GetAsync(callback);
            Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
            Assert.StartsWith(ExtensionReturn + "?", completed.Headers.Location!.AbsoluteUri);
            var completionQuery = QueryHelpers.ParseQuery(completed.Headers.Location.Query);
            Assert.Equal(query["state"].ToString(), completionQuery["state"].ToString());
            Assert.Equal("connected", completionQuery["status"].ToString());
            Assert.Equal(HttpStatusCode.Conflict, (await anonymous.GetAsync(callback)).StatusCode);
            Assert.Equal(query["code_challenge"].ToString(), WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier!))));
            Assert.Equal(1, webhookCalls);
            Guid id;
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var connection = await db.IntegrationConnections.SingleAsync(x => x.ExternalId == externalId);
                id = connection.Id;
                Assert.DoesNotContain("access-first", connection.ProtectedAccessToken!);
                Assert.DoesNotContain("refresh-first", connection.ProtectedRefreshToken!);
                connection.TokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            }

            var listing = await client.GetStringAsync("/api/connections");
            Assert.DoesNotContain("protectedAccessToken", listing, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("access-first", listing);
            denyWebhooks = true;
            var retry = await JsonAsync(await client.PostAsJsonAsync("/api/connections/Calendly/connect", new { returnUrl = ExtensionReturn, reconnectId = id }));
            var retryState = QueryHelpers.ParseQuery(new Uri(retry["url"]!.ToString()).Query)["state"].ToString();
            var failed = await anonymous.GetAsync("/api/connections/callback/calendly?state=" + retryState + "&code=test-code");
            Assert.Equal(HttpStatusCode.Redirect, failed.StatusCode);
            var failedQuery = QueryHelpers.ParseQuery(failed.Headers.Location!.Query);
            Assert.Equal("error", failedQuery["status"].ToString());
            Assert.Contains("Missing scope: webhooks:read", failedQuery["message"].ToString());
            using (var check = app.Services.CreateScope())
            {
                var db = check.ServiceProvider.GetRequiredService<AppDbContext>();
                var row = await db.IntegrationConnections.SingleAsync(x => x.Id == id);
                Assert.Equal(IntegrationStatus.WebhookError, row.Status);
                Assert.Contains("HTTP 403", row.LastError);
                row.Status = IntegrationStatus.Connected;
                row.TokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            }

            denyWebhooks = false;

            async Task<string> Refresh()
            {
                using var scope = app.Services.CreateScope();
                var session = scope.ServiceProvider.GetRequiredService<CalendlySession>();
                session.ConnectionId = id;

                return await session.GetAccessTokenAsync(default);
            }

            var tokens = await Task.WhenAll(Refresh(), Refresh(), Refresh());
            Assert.All(tokens, token => Assert.Equal("access-second", token));
            Assert.Equal(1, refreshes);
            using (var scope = app.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.Where(x => x.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.TokenExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
            }

            denyRefresh = true;
            await Assert.ThrowsAsync<ApiException>(Refresh);
            using (var scope = app.Services.CreateScope())
            {
                var connection = await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.SingleAsync(x => x.Id == id);
                Assert.Equal(IntegrationStatus.NeedsReconnect, connection.Status);
                Assert.Null(connection.ProtectedAccessToken);
                Assert.Null(connection.ProtectedRefreshToken);
            }
        }
        finally
        {
            using var scope = app.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.Where(x => x.ExternalId == externalId).ExecuteDeleteAsync();
        }
    }
}