using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TalentScout.Api.Integrations.LinkedIn;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using Xunit;

namespace TalentScout.Api.Tests;

public sealed class TestProfileSearchTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Search_override_resolves_the_stable_ID_and_leaves_message_delivery_real(bool enabled)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var searchCalls = 0;
        var profileCalls = 0;
        var sendCalls = 0;
        app.MapGet(
            "/api/v1/users/friend-public-id",
            () =>
            {
                profileCalls++;

                return Results.Json(new { provider_id = "ACo-canonical-id" });
            });
        app.MapPost(
            "/api/v1/linkedin/search",
            () =>
            {
                searchCalls++;

                return Results.Json(new { items = new[] { new { id = "normal-result" } }, cursor = "next-page" });
            });
        app.MapPost(
            "/api/v1/chats",
            () =>
            {
                sendCalls++;

                return Results.Json(new { message_id = "sent-message", chat_id = "chat" });
            });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var http = new HttpClient { BaseAddress = new Uri(address + "/api/v1/") };
        var transport = new UnipileHttpClient(http);
        var gateway = new UnipileLinkedInGateway(
            new TestAccountContext("account"),
            new UnipileSearchApi(transport),
            new UnipileMessagingApi(transport),
            Options.Create(new LinkedInOptions { TestProfileIdentifier = enabled ? "friend-public-id" : "" }),
            new UnipileProfilesApi(transport));
        var result = await gateway.SearchAsync(new ProfileSearch("any query", ["any-location"], 10, null), CancellationToken.None);
        Assert.Equal(enabled ? "ACo-canonical-id" : "normal-result", Assert.Single(result.Profiles).ExternalId);
        Assert.Equal(enabled ? null : "next-page", result.NextCursor);
        Assert.Equal(enabled ? 0 : 1, searchCalls);
        Assert.Equal(enabled ? 1 : 0, profileCalls);
        Assert.Equal(0, sendCalls);
        var sent = await gateway.SendAsync(new OutgoingMessage("ACo-canonical-id", "Synthetic test message", "test-key"), CancellationToken.None);
        Assert.Equal("unipile:account:sent-message", sent.ExternalId);
        Assert.Equal(1, sendCalls);
    }

    [Theory]
    [InlineData("Development", "friend-public-id", true)]
    [InlineData("Production", "friend-public-id", false)]
    [InlineData("Development", "https://www.linkedin.com/in/friend-public-id", false)]
    public void Search_override_is_validated_at_the_integration_boundary(string environment, string identifier, bool allowed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new TestEnvironment { EnvironmentName = environment });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["LinkedIn:TestProfileIdentifier"] = identifier
            }).Build();
        services.AddLinkedInIntegration(configuration);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<LinkedInOptions>>();
        if (allowed)
            Assert.Equal(identifier, options.Value.TestProfileIdentifier);
        else
            Assert.Throws<OptionsValidationException>(() => options.Value);
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}