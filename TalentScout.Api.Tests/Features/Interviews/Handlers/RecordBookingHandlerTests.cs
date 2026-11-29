using System.Net;
using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Interviews.Handlers;

public sealed class RecordBookingHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Booking_marks_an_invited_candidate_as_interview_booked_without_sending_messages()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var enrollment = await InvitedAsync(app, client);

        // Act
        var response = await client.PostAsJsonAsync("/api/interviews/bookings", Booking(enrollment));

        // Assert
        response.EnsureSuccessStatusCode();
        Assert.Equal("InterviewBooked", await GetStatusAsync(client, enrollment));
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Fact]
    public async Task Duplicate_booking_returns_the_same_interview()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var enrollment = await InvitedAsync(app, client);
        var booking = Booking(enrollment);

        // Act
        var first = await JsonAsync(await client.PostAsJsonAsync("/api/interviews/bookings", booking));
        var second = await JsonAsync(await client.PostAsJsonAsync("/api/interviews/bookings", booking));

        // Assert
        Assert.Equal(first["id"]!.ToString(), second["id"]!.ToString());
        Assert.Equal("InterviewBooked", await GetStatusAsync(client, enrollment));
        Assert.Equal(2, app.LinkedIn.Sent.Count);
    }

    [Fact]
    public async Task Booking_without_a_sent_invitation_is_rejected()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);

        // Act
        var response = await client.PostAsJsonAsync("/api/interviews/bookings", Booking(enrollment));

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    private static async Task<Guid> InvitedAsync(TestApi app, HttpClient client)
    {
        var (campaign, enrollment) = await InterestedAsync(client, true);
        await app.ClearSendDelayAsync(campaign);
        await SendInvitationAsync(client, enrollment);

        return enrollment;
    }

    private static object Booking(Guid enrollment)
    {
        var startsAt = DateTimeOffset.UtcNow.AddDays(1);

        return new { enrollmentId = enrollment, provider = "calendly", externalBookingId = Guid.NewGuid().ToString(), startsAt, endsAt = startsAt.AddMinutes(30) };
    }
}