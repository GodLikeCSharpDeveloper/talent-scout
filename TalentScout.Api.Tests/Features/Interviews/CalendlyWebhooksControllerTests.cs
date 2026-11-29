using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace TalentScout.Api.Tests.Features.Interviews;

public sealed class CalendlyWebhooksControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Booking_for_another_Calendly_account_does_not_change_the_candidate()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment, token) = await InvitedAsync(app, client);
        using var request = CalendlyRequest(BookingBody(token, "https://api.calendly.com/users/another"));

        // Act
        (await client.SendAsync(request)).EnsureSuccessStatusCode();

        // Assert
        Assert.Equal("InterviewInvitationSent", await GetStatusAsync(client, enrollment));
    }

    [Fact]
    public async Task Repeated_booking_marks_the_interview_booked_once()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment, token) = await InvitedAsync(app, client);
        var body = BookingBody(token, TestConstants.CalendlyUserUri);

        // Act
        for (var i = 0; i < 2; i++)
        {
            using var request = CalendlyRequest(body);
            (await client.SendAsync(request)).EnsureSuccessStatusCode();
        }

        // Assert
        Assert.Equal("InterviewBooked", await GetStatusAsync(client, enrollment));
        var page = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates/page"));
        Assert.Equal("InterviewBooked", page["items"]![0]!["linkedInStatus"]!.ToString());
        Assert.NotNull(page["items"]![0]!["interviewStartsAt"]);
        Assert.Equal(1, await InDatabaseAsync(app, db => db.Interviews.CountAsync(x => x.EnrollmentId == enrollment)));
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Theory]
    [InlineData(-240, false)]
    [InlineData(240, false)]
    [InlineData(0, true)]
    public async Task Stale_future_or_tampered_signatures_are_rejected(int age, bool tamper)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        using var request = CalendlyRequest("{}", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + age, tamper ? "{\"changed\":true}" : null);

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unsigned_webhook_is_rejected_even_with_an_API_key()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await client.PostAsync("/api/webhooks/calendly", new StringContent("{}", Encoding.UTF8, "application/json"));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Signed_event_for_an_unrelated_booking_is_acknowledged()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        using var request = CalendlyRequest("{\"event\":\"invitee.created\",\"payload\":{\"tracking\":{\"utm_content\":\"unrelated-campaign\"}}}");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.True(response.IsSuccessStatusCode);
    }

    private static async Task<(Guid Campaign, Guid Enrollment, Guid Token)> InvitedAsync(TestApi app, HttpClient client)
    {
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await app.ClearSendDelayAsync(campaign);
        await SendInvitationAsync(client, enrollment);
        var token = await InDatabaseAsync(app, async db => (await db.Enrollments.FindAsync(enrollment))!.InterviewBookingToken!.Value);

        return (campaign, enrollment, token);
    }

    private static string BookingBody(Guid token, string calendlyUser)
    {
        var startsAt = DateTimeOffset.UtcNow.AddDays(1);
        var eventUri = $"https://api.calendly.com/scheduled_events/{Guid.NewGuid()}";

        return JsonSerializer.Serialize(
            new
            {
                @event = "invitee.created",
                payload = new
                {
                    uri = eventUri + "/invitees/" + Guid.NewGuid(), @event = eventUri,
                    tracking = new { utm_content = token.ToString("N"), utm_source = "talentscout" },
                    scheduled_event = new { uri = eventUri, start_time = startsAt, end_time = startsAt.AddMinutes(30), event_memberships = new[] { new { user = calendlyUser } } }
                }
            });
    }
}