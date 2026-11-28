using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TalentScout.Api.Integrations.Scheduling.Calendly;
using TalentScout.Api.Shared;
using Xunit;

namespace TalentScout.Api.Tests;

public sealed class CalendlyHttpTests
{
    [Fact]
    public async Task Typed_Calendly_API_registers_once_and_reads_scheduled_event_without_following_foreign_urls()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var subscriptions = new List<object>();
        var eventReads = 0;
        var denySubscriptions = false;
        app.MapGet("/users/me", () => Results.Json(new { resource = new { uri = "https://api.calendly.com/users/user", current_organization = "https://api.calendly.com/organizations/org" } }));
        app.MapGet(
            "/webhook_subscriptions",
            () => denySubscriptions
                ? Results.Json(new { message = "Missing scope: webhooks:read" }, statusCode: 403)
                : Results.Json(new { collection = subscriptions }));
        app.MapPost(
            "/webhook_subscriptions",
            async (HttpRequest request) =>
            {
                var body = (await request.ReadFromJsonAsync<JsonNode>())!;
                Assert.Equal("test-signing-key", body["signing_key"]!.ToString());
                Assert.Equal("invitee.created", body["events"]![0]!.ToString());
                subscriptions.Add(new { callback_url = body["url"]!.ToString(), state = "active", events = new[] { "invitee.created" } });

                return Results.Json(new { resource = new { uri = "subscription" } }, statusCode: 201);
            });
        app.MapGet(
            "/scheduled_events/event",
            () =>
            {
                eventReads++;

                return Results.Json(new { resource = new { uri = "https://api.calendly.com/scheduled_events/event", start_time = "2026-12-01T10:00:00Z", end_time = "2026-12-01T10:30:00Z" } });
            });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var http = new HttpClient { BaseAddress = new Uri(address) };
        var api = new CalendlyApi(http);
        await api.EnsureWebhookAsync("https://test.invalid/api/webhooks/calendly", "test-signing-key", CancellationToken.None);
        await api.EnsureWebhookAsync("https://test.invalid/api/webhooks/calendly", "test-signing-key", CancellationToken.None);
        Assert.Single(subscriptions);
        Assert.Equal(30, ((await api.GetEventAsync("https://api.calendly.com/scheduled_events/event", CancellationToken.None)).EndTime - DateTimeOffset.Parse("2026-12-01T10:00:00Z")).TotalMinutes);
        await Assert.ThrowsAsync<ApiException>(() => api.GetEventAsync("https://evil.invalid/scheduled_events/event", CancellationToken.None));
        Assert.Equal(1, eventReads);
        denySubscriptions = true;
        var denied = await Assert.ThrowsAsync<ApiException>(() => api.EnsureWebhookAsync("https://test.invalid/api/webhooks/calendly", "test-signing-key", default));
        Assert.Contains("HTTP 403", denied.Message);
        Assert.Contains("/webhook_subscriptions", denied.Message);
        Assert.Contains("Missing scope: webhooks:read", denied.Message);
    }
}