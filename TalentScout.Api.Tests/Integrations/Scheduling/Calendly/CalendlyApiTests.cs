using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TalentScout.Api.Integrations.Scheduling.Calendly;
using TalentScout.Api.Shared;

namespace TalentScout.Api.Tests.Integrations.Scheduling.Calendly;

public sealed class CalendlyApiTests : IAsyncLifetime
{
    private const string WebhookUrl = "https://test.invalid/api/webhooks/calendly";
    private const string SigningKey = "test-signing-key";
    private const string EventUri = "https://api.calendly.com/scheduled_events/event";

    private readonly List<JsonNode> subscriptions = [];
    private bool denySubscriptions;
    private int eventReads;
    private HttpClient? http;
    private FakeProviderServer? server;

    private CalendlyApi Api => new(http!);

    public async Task InitializeAsync()
    {
        server = await FakeProviderServer.StartAsync(Map);
        http = new HttpClient { BaseAddress = server.BaseAddress };
    }

    public async Task DisposeAsync()
    {
        http?.Dispose();
        if (server is not null)
            await server.DisposeAsync();
    }

    [Fact]
    public async Task Ensuring_the_webhook_twice_registers_one_subscription()
    {
        // Act
        await Api.EnsureWebhookAsync(WebhookUrl, SigningKey, CancellationToken.None);
        await Api.EnsureWebhookAsync(WebhookUrl, SigningKey, CancellationToken.None);

        // Assert
        var subscription = Assert.Single(subscriptions);
        Assert.Equal(SigningKey, subscription["signing_key"]!.ToString());
        Assert.Equal("invitee.created", subscription["events"]![0]!.ToString());
        Assert.Equal(WebhookUrl, subscription["url"]!.ToString());
    }

    [Fact]
    public async Task Scheduled_event_is_read_from_the_Calendly_API()
    {
        // Act
        var scheduled = await Api.GetEventAsync(EventUri, CancellationToken.None);

        // Assert
        Assert.Equal(30, (scheduled.EndTime - DateTimeOffset.Parse("2026-12-01T10:00:00Z")).TotalMinutes);
        Assert.Equal(1, eventReads);
    }

    [Fact]
    public async Task Scheduled_event_on_a_foreign_host_is_rejected_without_a_request()
    {
        // Act
        var exception = await Record.ExceptionAsync(() => Api.GetEventAsync("https://evil.invalid/scheduled_events/event", CancellationToken.None));

        // Assert
        Assert.IsType<ApiException>(exception);
        Assert.Equal(0, eventReads);
    }

    [Fact]
    public async Task Denied_webhook_listing_reports_the_status_path_and_provider_message()
    {
        // Arrange
        denySubscriptions = true;

        // Act
        var exception = await Record.ExceptionAsync(() => Api.EnsureWebhookAsync(WebhookUrl, SigningKey, CancellationToken.None));

        // Assert
        var denied = Assert.IsType<ApiException>(exception);
        Assert.Contains("HTTP 403", denied.Message);
        Assert.Contains("/webhook_subscriptions", denied.Message);
        Assert.Contains("Missing scope: webhooks:read", denied.Message);
    }

    private void Map(WebApplication app)
    {
        app.MapGet("/users/me", () => Results.Json(new { resource = new { uri = "https://api.calendly.com/users/user", current_organization = "https://api.calendly.com/organizations/org" } }));
        app.MapGet(
            "/webhook_subscriptions",
            () => denySubscriptions
                ? Results.Json(new { message = "Missing scope: webhooks:read" }, statusCode: 403)
                : Results.Json(new { collection = subscriptions.Select(x => new { callback_url = x["url"]!.ToString(), state = "active", events = new[] { "invitee.created" } }) }));
        app.MapPost(
            "/webhook_subscriptions",
            async (HttpRequest request) =>
            {
                subscriptions.Add((await request.ReadFromJsonAsync<JsonNode>())!);

                return Results.Json(new { resource = new { uri = "subscription" } }, statusCode: 201);
            });
        app.MapGet(
            "/scheduled_events/event",
            () =>
            {
                eventReads++;

                return Results.Json(new { resource = new { uri = EventUri, start_time = "2026-12-01T10:00:00Z", end_time = "2026-12-01T10:30:00Z" } });
            });
    }
}