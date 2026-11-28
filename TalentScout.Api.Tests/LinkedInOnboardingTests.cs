using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using Xunit;

namespace TalentScout.Api.Tests;

public sealed partial class RecruitmentTests
{
    [Fact]
    public async Task Signed_in_user_must_connect_LinkedIn_through_Unipile_before_using_the_workspace()
    {
        await using var app = new TestApi(
            database.ConnectionString,
            services =>
                services.Configure<ConnectionOptions>(x => x.PublicBaseUrl = "https://api.talentscout.invalid"));
        await app.StartAsync();
        var user = new ApplicationUser { LinkedInSubject = "onboarding-" + Guid.NewGuid().ToString("N"), Name = "New recruiter" };
        string token;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.Add(user);
            await db.SaveChangesAsync();
            (token, _) = await scope.ServiceProvider.GetRequiredService<SessionService>().CreateAsync(user.Id, default);
        }

        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            var blocked = await client.GetAsync("/api/campaigns");
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            Assert.Equal(LinkedInOnboarding.RequiredCode, JsonNode.Parse(await blocked.Content.ReadAsStringAsync())!["code"]!.ToString());

            var me = await JsonAsync(await client.GetAsync("/api/auth/me"));
            Assert.False((bool)me["linkedInConnected"]!);
            Assert.True((bool)me["linkedInConnectionRequired"]!);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/connections")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/realtime/ticket", new { })).StatusCode);
            Assert.NotEqual(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/connections/linkedin/connect", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/connections/calendly/connect", new { })).StatusCode);

            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.IntegrationConnections.Add(
                    new IntegrationConnection
                    {
                        OwnerId = user.Id, Provider = IntegrationProvider.LinkedIn,
                        ExternalId = "onboarding-" + user.Id.ToString("N"), Name = "New recruiter", Status = IntegrationStatus.Disconnected
                    });
                await db.SaveChangesAsync();
            }

            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/campaigns")).StatusCode);

            using (var scope = app.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.IgnoreQueryFilters()
                    .Where(x => x.OwnerId == user.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, IntegrationStatus.Connected));
            }

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/campaigns")).StatusCode);
            Assert.True((bool)(await JsonAsync(await client.GetAsync("/api/auth/me")))["linkedInConnected"]!);
            using (var scope = app.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.IgnoreQueryFilters()
                    .Where(x => x.OwnerId == user.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, IntegrationStatus.NeedsReconnect));
            }

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/campaigns")).StatusCode);
        }
        finally
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.IntegrationConnections.IgnoreQueryFilters().Where(x => x.OwnerId == user.Id).ExecuteDeleteAsync();
            await db.Sessions.Where(x => x.UserId == user.Id).ExecuteDeleteAsync();
            await db.Users.Where(x => x.Id == user.Id).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Unipile_status_events_do_not_reconnect_an_account_the_user_disconnected()
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        var externalId = "disconnected-" + Guid.NewGuid().ToString("N");
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.IntegrationConnections.Add(new IntegrationConnection { Provider = IntegrationProvider.LinkedIn, ExternalId = externalId, Name = "Old sender", Status = IntegrationStatus.Disconnected });
            await db.SaveChangesAsync();
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/unipile")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { AccountStatus = new { account_id = externalId, account_type = "LINKEDIN", message = "OK" } }), Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-Unipile-Secret", WebhookSecret);
            (await client.SendAsync(request)).EnsureSuccessStatusCode();
            using var check = app.Services.CreateScope();
            Assert.Equal(
                IntegrationStatus.Disconnected,
                await check.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections
                    .Where(x => x.ExternalId == externalId).Select(x => x.Status).SingleAsync());
        }
        finally
        {
            using var scope = app.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.Where(x => x.ExternalId == externalId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Unipile_callback_for_an_account_owned_by_another_workspace_finishes_with_an_error()
    {
        var externalId = "foreign-" + Guid.NewGuid().ToString("N");
        var otherUser = new ApplicationUser { LinkedInSubject = "other-" + Guid.NewGuid().ToString("N"), Name = "Other recruiter" };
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
        provider.MapGet("/api/v1/accounts/{id}", (string id) => Results.Json(new { id, name = "Shared sender", type = "LINKEDIN" }));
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
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.Add(otherUser);
            db.IntegrationConnections.Add(new IntegrationConnection { OwnerId = otherUser.Id, Provider = IntegrationProvider.LinkedIn, ExternalId = externalId, Name = "Shared sender" });
            await db.SaveChangesAsync();
        }

        try
        {
            (await client.PostAsJsonAsync("/api/connections/LinkedIn/connect", new { returnUrl = ExtensionReturn })).EnsureSuccessStatusCode();
            var ticket = QueryHelpers.ParseQuery(new Uri(hosted.GetProperty("notify_url").GetString()!).Query)["ticket"].ToString();
            using var anonymous = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            (await anonymous.PostAsJsonAsync(
                "/api/connections/callback/unipile?ticket=" + ticket,
                new { status = "CREATION_SUCCESS", account_id = externalId, name = ticket })).EnsureSuccessStatusCode();
            var completed = await anonymous.GetAsync("/api/connections/complete?ticket=" + ticket);
            Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
            var result = QueryHelpers.ParseQuery(completed.Headers.Location!.Query);
            Assert.Equal("error", result["status"].ToString());
            Assert.Contains("another TalentScout workspace", result["message"].ToString());
        }
        finally
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.IntegrationConnections.IgnoreQueryFilters().Where(x => x.ExternalId == externalId).ExecuteDeleteAsync();
            await db.Users.Where(x => x.Id == otherUser.Id).ExecuteDeleteAsync();
        }
    }
}