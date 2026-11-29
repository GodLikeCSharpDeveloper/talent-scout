using System.Text.Json.Nodes;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TalentScout.Api.Features.LinkedIn;
using TalentScout.Api.Features.LinkedIn.Handlers;
using TalentScout.Api.Features.LinkedIn.Requests;
using TalentScout.Api.Features.LinkedIn.Validators;
using TalentScout.Api.Integrations.LinkedIn;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using TalentScout.Api.Shared;

namespace TalentScout.Api.Tests.Features.LinkedIn;

public sealed class LinkedInWebhookStartupServiceTests
{
    private const string CallbackUrl = "https://talentscout.invalid/api/webhooks/unipile";
    private const string Secret = "startup-tests-webhook-secret-32-characters";
    private const string ApiKey = "test-unipile-key";

    [Fact]
    public async Task Startup_registers_all_subscriptions_before_other_workers_start()
    {
        // Arrange
        var administration = new TestLinkedInAdministration();
        var createdWhenWorkersStarted = -1;
        var probe = new StartupProbe(() => createdWhenWorkersStarted = administration.Created.Count);
        using var host = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration), probe: probe);

        // Act
        await host.StartAsync();

        // Assert
        Assert.True(probe.Started);
        Assert.Equal(3, createdWhenWorkersStarted);
        Assert.Equal(
            [LinkedInWebhookKind.Messages, LinkedInWebhookKind.Connections, LinkedInWebhookKind.AccountStatus],
            administration.Created.Select(x => x.Kind));
    }

    [Fact]
    public async Task Startup_registers_subscriptions_with_the_configured_callback_and_secret()
    {
        // Arrange
        var administration = new TestLinkedInAdministration();
        using var host = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration));

        // Act
        await host.StartAsync();

        // Assert
        Assert.Equal(3, administration.Created.Count);
        Assert.All(
            administration.Created,
            x =>
            {
                Assert.Equal(CallbackUrl, x.Url);
                Assert.Equal(Secret, x.Secret);
                Assert.StartsWith("TalentScout/workspace/", x.Name);
            });
    }

    [Fact]
    public async Task Restart_reuses_existing_subscriptions_including_paginated_results()
    {
        // Arrange
        var administration = new TestLinkedInAdministration { PageSize = 1 };
        administration.Webhooks.Add(new LinkedInWebhook("other", "Another application", "https://other.invalid/hook"));
        await StartAndStopAsync(services => services.AddSingleton<ILinkedInAdministration>(administration));

        // Act
        await StartAndStopAsync(services => services.AddSingleton<ILinkedInAdministration>(administration));

        // Assert
        Assert.Equal(3, administration.Created.Count);
        Assert.Equal(4, administration.Webhooks.Count);
        Assert.Equal(5, administration.ListCalls);
    }

    [Theory]
    [InlineData(null, "Unipile")]
    [InlineData("", "Unipile")]
    [InlineData(ApiKey, "Disabled")]
    public async Task Unconfigured_integration_starts_without_contacting_the_provider(string? key, string provider)
    {
        // Arrange
        var administration = new TestLinkedInAdministration();
        var probe = new StartupProbe();
        using var host = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration), key, provider, "", probe);

        // Act
        await host.StartAsync();

        // Assert
        Assert.True(probe.Started);
        Assert.Equal(0, administration.ListCalls);
        Assert.Empty(administration.Created);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://talentscout.invalid/api/webhooks/unipile")]
    [InlineData("https://talentscout.invalid/wrong-path")]
    public async Task Invalid_callback_configuration_prevents_workers_from_starting(string url)
    {
        // Arrange
        var administration = new TestLinkedInAdministration();
        var probe = new StartupProbe();
        using var host = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration), url: url, probe: probe);

        // Act
        var exception = await Record.ExceptionAsync(() => host.StartAsync());

        // Assert
        Assert.IsType<OptionsValidationException>(exception);
        Assert.False(probe.Started);
        Assert.Equal(0, administration.ListCalls);
        Assert.Empty(administration.Created);
    }

    [Fact]
    public async Task Provider_failure_during_registration_prevents_workers_from_starting()
    {
        // Arrange
        var administration = new TestLinkedInAdministration { FailNextCreation = LinkedInWebhookKind.Connections };
        var probe = new StartupProbe();
        using var host = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration), probe: probe);

        // Act
        var exception = await Record.ExceptionAsync(() => host.StartAsync());

        // Assert
        Assert.IsType<HttpRequestException>(exception);
        Assert.False(probe.Started);
        Assert.Equal(LinkedInWebhookKind.Messages, Assert.Single(administration.Created).Kind);
    }

    [Fact]
    public async Task Restart_after_partial_provider_failure_creates_only_missing_subscriptions()
    {
        // Arrange
        var administration = new TestLinkedInAdministration { FailNextCreation = LinkedInWebhookKind.Connections };
        using (var failed = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration)))
            await Record.ExceptionAsync(() => failed.StartAsync());
        using var restarted = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration));

        // Act
        await restarted.StartAsync();

        // Assert
        Assert.Equal(
            [LinkedInWebhookKind.Messages, LinkedInWebhookKind.Connections, LinkedInWebhookKind.AccountStatus],
            administration.Created.Select(x => x.Kind));
    }

    [Fact]
    public async Task Repeated_provider_cursor_fails_startup_instead_of_looping_forever()
    {
        // Arrange
        var administration = new TestLinkedInAdministration { RepeatCursor = true };
        using var host = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration));

        // Act
        var exception = await Record.ExceptionAsync(() => host.StartAsync());

        // Assert
        Assert.Equal(502, Assert.IsType<ApiException>(exception).Status);
        Assert.Equal(2, administration.ListCalls);
        Assert.Empty(administration.Created);
    }

    [Fact]
    public async Task Startup_cancellation_is_propagated_to_provider_operations()
    {
        // Arrange
        var administration = new TestLinkedInAdministration { BlockRead = true };
        using var host = CreateHost(services => services.AddSingleton<ILinkedInAdministration>(administration));
        using var cancellation = new CancellationTokenSource();

        // Act
        var start = host.StartAsync(cancellation.Token);
        cancellation.Cancel();
        var exception = await Record.ExceptionAsync(() => start);

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Empty(administration.Created);
    }

    [Fact]
    public async Task Startup_registers_webhooks_through_the_Unipile_HTTP_API()
    {
        // Arrange
        var provider = new FakeUnipileWebhooks();
        await using var server = await provider.StartAsync();

        // Act
        await StartAndStopAsync(services => UseUnipileApi(services, server));

        // Assert
        Assert.Equal(1, provider.ListCalls);
        Assert.All(provider.ApiKeys, key => Assert.Equal(ApiKey, key));
        Assert.Collection(
            provider.Created,
            messages =>
            {
                Assert.Equal("messaging", messages["source"]!.ToString());
                Assert.Equal("message_received", messages["events"]![0]!.ToString());
            },
            relations =>
            {
                Assert.Equal("users", relations["source"]!.ToString());
                Assert.Equal("new_relation", relations["events"]![0]!.ToString());
            },
            account => Assert.Equal("account_status", account["source"]!.ToString()));
        Assert.All(
            provider.Created,
            request =>
            {
                Assert.Equal(CallbackUrl, request["request_url"]!.ToString());
                Assert.Null(request["account_ids"]);
                Assert.Equal("json", request["format"]!.ToString());
                Assert.True(request["enabled"]!.GetValue<bool>());
                Assert.Equal("X-Unipile-Secret", request["headers"]![0]!["key"]!.ToString());
                Assert.Equal(Secret, request["headers"]![0]!["value"]!.ToString());
                Assert.Contains(
                    request["headers"]!.AsArray(),
                    header => header!["key"]!.ToString() == "Content-Type" && header["value"]!.ToString() == "application/json");
            });
    }

    [Fact]
    public async Task Restart_through_the_Unipile_HTTP_API_does_not_create_duplicate_webhooks()
    {
        // Arrange
        var provider = new FakeUnipileWebhooks();
        await using var server = await provider.StartAsync();
        await StartAndStopAsync(services => UseUnipileApi(services, server));

        // Act
        await StartAndStopAsync(services => UseUnipileApi(services, server));

        // Assert
        Assert.Equal(3, provider.Created.Count);
        Assert.Equal(2, provider.ListCalls);
        Assert.Equal(5, provider.ApiKeys.Count);
        Assert.All(provider.ApiKeys, key => Assert.Equal(ApiKey, key));
    }

    private static IHost CreateHost(
        Action<IServiceCollection> configure,
        string? key = ApiKey,
        string provider = "Unipile",
        string url = CallbackUrl,
        StartupProbe? probe = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["UnipileLinkedIn:Provider"] = provider,
                ["UnipileLinkedIn:BaseUrl"] = "https://unipile.invalid",
                ["UnipileLinkedIn:ApiKey"] = key,
                ["UnipileLinkedIn:WebhookSecret"] = Secret,
                ["UnipileLinkedIn:WebhookUrl"] = url
            }).Build();

        return new HostBuilder().ConfigureServices(services =>
        {
            services.AddLogging();
            services.AddLinkedInIntegration(configuration);
            configure(services);
            services.AddScoped<RegisterLinkedInWebhooksHandler>();
            services.AddScoped<IValidator<RegisterLinkedInWebhooksRequest>, RegisterLinkedInWebhooksValidator>();
            services.AddHostedService<LinkedInWebhookStartupService>();
            if (probe is not null)
                services.AddSingleton<IHostedService>(probe);
        }).Build();
    }

    private static async Task StartAndStopAsync(Action<IServiceCollection> configure)
    {
        using var host = CreateHost(configure);
        await host.StartAsync();
        await host.StopAsync();
    }

    private static void UseUnipileApi(IServiceCollection services, FakeProviderServer server)
    {
        services.AddHttpClient<IUnipileHttpClient, UnipileHttpClient>()
            .ConfigureHttpClient(http => http.BaseAddress = server.UnipileApiAddress());
    }

    private sealed class FakeUnipileWebhooks
    {
        public List<JsonNode> Created { get; } = [];
        public List<string> ApiKeys { get; } = [];
        public int ListCalls { get; private set; }

        public Task<FakeProviderServer> StartAsync()
        {
            return FakeProviderServer.StartAsync(app =>
            {
                app.MapGet(
                    "/api/v1/webhooks",
                    (HttpContext context) =>
                    {
                        ListCalls++;
                        ApiKeys.Add(context.Request.Headers["X-API-KEY"].ToString());

                        return Results.Json(
                            new
                            {
                                @object = "WebhookList",
                                items = Created.Select((x, i) => new { id = "webhook-" + i, name = x["name"]!.ToString(), request_url = x["request_url"]!.ToString() }),
                                cursor = (string?)null
                            });
                    });
                app.MapPost(
                    "/api/v1/webhooks",
                    async (HttpContext context) =>
                    {
                        ApiKeys.Add(context.Request.Headers["X-API-KEY"].ToString());
                        Created.Add((await context.Request.ReadFromJsonAsync<JsonNode>())!);

                        return Results.Json(new { @object = "WebhookCreated", webhook_id = "webhook-" + (Created.Count - 1) }, statusCode: 201);
                    });
            });
        }
    }

    private sealed class StartupProbe(Action? onStart = null) : IHostedService
    {
        public bool Started { get; private set; }

        public Task StartAsync(CancellationToken ct)
        {
            onStart?.Invoke();
            Started = true;

            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken ct)
        {
            return Task.CompletedTask;
        }
    }
}