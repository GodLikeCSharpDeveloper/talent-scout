using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Data.Persistence;
using Xunit;

namespace TalentScout.Api.Tests;

public sealed partial class RecruitmentTests
{
    private const string CalendlyTestSigningKey = "calendly-tests-signing-key-32-characters";

    private static HttpRequestMessage CalendlyRequest(string body, long? at = null, string? signatureBody = null)
    {
        var timestamp = at ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signed = Encoding.UTF8.GetBytes(timestamp + "." + (signatureBody ?? body));
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(CalendlyTestSigningKey), signed)).ToLowerInvariant();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/calendly") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("Calendly-Webhook-Signature", $"t={timestamp},v1={signature}");

        return request;
    }

    [Fact]
    public async Task Personal_link_sent_then_Calendly_booking_updates_the_candidate_and_deduplicates()
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await SendIntroductionAsync(client, enrollment);
        await ReplyAsync(client, enrollment);
        await AnalyzeReplyAsync(client, enrollment);
        await app.ClearSendDelayAsync(campaign);
        await SendInvitationAsync(client, enrollment);
        Guid token;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            token = (await db.Enrollments.FindAsync(enrollment))!.InterviewBookingToken!.Value;
        }

        var text = app.LinkedIn.Sent.Last().Text;
        Assert.Contains("utm_content=" + token.ToString("N"), text);
        Assert.DoesNotContain("utm_content=" + enrollment, text);
        var before = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates/page"));
        Assert.Equal("InterviewLinkSent", before["items"]![0]!["linkedInStatus"]!.ToString());
        var startsAt = DateTimeOffset.UtcNow.AddDays(1);
        var eventId = Guid.NewGuid();
        var eventUri = $"https://api.calendly.com/scheduled_events/{eventId}";
        var body = JsonSerializer.Serialize(
            new
            {
                @event = "invitee.created",
                payload = new
                {
                    uri = eventUri + "/invitees/" + Guid.NewGuid(), @event = eventUri,
                    tracking = new { utm_content = token.ToString("N"), utm_source = "talentscout" },
                    scheduled_event = new { uri = eventUri, start_time = startsAt, end_time = startsAt.AddMinutes(30), event_memberships = new[] { new { user = "https://api.calendly.com/users/test" } } }
                }
            });
        using (var wrongAccount = CalendlyRequest(body.Replace("https://api.calendly.com/users/test", "https://api.calendly.com/users/another")))
            (await client.SendAsync(wrongAccount)).EnsureSuccessStatusCode();
        Assert.Equal("InterviewInvitationSent", await GetStatusAsync(client, enrollment));
        for (var i = 0; i < 2; i++)
        {
            using var request = CalendlyRequest(body);
            (await client.SendAsync(request)).EnsureSuccessStatusCode();
        }

        Assert.Equal("InterviewBooked", await GetStatusAsync(client, enrollment));
        var after = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates/page"));
        Assert.Equal("InterviewBooked", after["items"]![0]!["linkedInStatus"]!.ToString());
        Assert.NotNull(after["items"]![0]!["interviewStartsAt"]);
        using var check = app.Services.CreateScope();
        Assert.Equal(1, await check.ServiceProvider.GetRequiredService<AppDbContext>().Interviews.CountAsync(x => x.EnrollmentId == enrollment));
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Theory]
    [InlineData(-240, false)]
    [InlineData(240, false)]
    [InlineData(0, true)]
    public async Task Calendly_rejects_stale_future_or_tampered_signatures(int age, bool tamper)
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        using var request = CalendlyRequest("{}", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + age, tamper ? "{\"changed\":true}" : null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Calendly_acknowledges_unrelated_events_and_requires_a_signature_even_with_API_key()
    {
        await using var app = new TestApi(database.ConnectionString);
        using var client = await app.StartAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/webhooks/calendly", new StringContent("{}", Encoding.UTF8, "application/json"))).StatusCode);
        using var request = CalendlyRequest("{\"event\":\"invitee.created\",\"payload\":{\"tracking\":{\"utm_content\":\"unrelated-campaign\"}}}");
        (await client.SendAsync(request)).EnsureSuccessStatusCode();
    }
}