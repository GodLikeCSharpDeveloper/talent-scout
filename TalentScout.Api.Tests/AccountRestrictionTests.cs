using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;
using TalentScout.Api.Shared;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using Xunit;

namespace TalentScout.Api.Tests;

public sealed partial class RecruitmentTests
{
    private static async Task ClearRestrictionsAsync(ILinkedInAccountHealth health)
    {
        foreach (var scope in Enum.GetValues<LinkedInRestrictionScope>())
            await health.ClearAsync(scope, CancellationToken.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Provider_invitation_limit_is_shared_and_prevents_repeated_HTTP_without_blocking_profile_reads(bool retryHeader)
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        using var healthScope = app.Services.CreateScope();
        var health = healthScope.ServiceProvider.GetRequiredService<ILinkedInAccountHealth>();
        await ClearRestrictionsAsync(health);
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            await using var upstream = builder.Build();
            var sends = 0;
            upstream.MapPost(
                "/users/invite",
                (HttpResponse response) =>
                {
                    sends++;
                    if (retryHeader)
                        response.Headers["Retry-After"] = "120";

                    return Results.Json(new { type = "errors/cannot_resend_yet", title = "Cannot resend yet", detail = "Temporary provider limit." }, statusCode: 422);
                });
            upstream.MapGet("/users/person", () => Results.Json(new { provider_id = "person" }));
            await upstream.StartAsync();
            var address = upstream.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var http = new HttpClient { BaseAddress = new Uri(address) };
            var transport = new UnipileHttpClient(http, health);
            var before = DateTimeOffset.UtcNow;
            var error = await Assert.ThrowsAsync<ApiException>(() => transport.PostAsync<object>("users/invite", new { }, CancellationToken.None));
            Assert.NotNull(error.RetryAt);
            var issue = (await health.GetAsync(CancellationToken.None))!;
            Assert.Equal(LinkedInRestrictionScope.Invitations, issue.Scope);
            Assert.InRange(issue.RetryAt!.Value, before.AddSeconds(retryHeader ? 120 : 3600), DateTimeOffset.UtcNow.AddSeconds(retryHeader ? 120 : 3600));
            await Assert.ThrowsAsync<ApiException>(() => transport.PostAsync<object>("users/invite", new { }, CancellationToken.None));
            Assert.Equal(1, sends);
            Assert.Equal("person", (await transport.GetAsync<UnipileProfile>("users/person", CancellationToken.None)).ProviderId);
            await health.GuardAsync(LinkedInRestrictionScope.Messages, CancellationToken.None);
            var status = await JsonAsync(await client.GetAsync("/api/integrations/linkedin"));
            Assert.Equal("Invitations", status["accountRestriction"]!["scope"]!.ToString());
        }
        finally
        {
            await ClearRestrictionsAsync(health);
        }
    }

    [Fact]
    public async Task Account_status_webhook_does_not_clear_invitation_quota_and_reconnect_clears_only_disconnection()
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        using var healthScope = app.Services.CreateScope();
        var health = healthScope.ServiceProvider.GetRequiredService<ILinkedInAccountHealth>();
        await ClearRestrictionsAsync(health);
        try
        {
            async Task Event(string status)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/unipile")
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { AccountStatus = new { account_id = "test-account", account_type = "LINKEDIN", message = status } }), Encoding.UTF8, "application/json")
                };
                request.Headers.Add("X-Unipile-Secret", WebhookSecret);
                (await client.SendAsync(request)).EnsureSuccessStatusCode();
            }

            await health.BlockAsync(LinkedInRestrictionScope.Invitations, "quota", "Invitation limit", DateTimeOffset.UtcNow.AddHours(1), CancellationToken.None);
            await Event("OK");
            Assert.Equal(LinkedInRestrictionScope.Invitations, (await health.GetAsync(CancellationToken.None))!.Scope);
            await Event("CREDENTIALS");
            Assert.Equal(LinkedInRestrictionScope.Account, (await health.GetAsync(CancellationToken.None))!.Scope);
            await Assert.ThrowsAsync<ApiException>(() => health.GuardAsync(LinkedInRestrictionScope.Messages, CancellationToken.None));
            await Event("OK");
            Assert.Null(await health.GetAsync(CancellationToken.None));
        }
        finally
        {
            await ClearRestrictionsAsync(health);
        }
    }

    [Fact]
    public async Task Known_account_block_defers_delivery_without_claiming_an_unknown_send()
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        using var healthScope = app.Services.CreateScope();
        var health = healthScope.ServiceProvider.GetRequiredService<ILinkedInAccountHealth>();
        await ClearRestrictionsAsync(health);
        try
        {
            await health.BlockAsync(LinkedInRestrictionScope.Account, "disconnected", "Reconnect LinkedIn", null, CancellationToken.None);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsync($"/api/enrollments/{enrollment}/send-introduction", null)).StatusCode);
            using var check = app.Services.CreateScope();
            var message = await check.ServiceProvider.GetRequiredService<AppDbContext>().Messages.SingleAsync(x => x.EnrollmentId == enrollment);
            Assert.Equal(DeliveryStatus.Pending, message.Delivery);
            Assert.Null(message.AttemptedAt);
            Assert.Empty(app.LinkedIn.Sent);
        }
        finally
        {
            await ClearRestrictionsAsync(health);
        }
    }
}