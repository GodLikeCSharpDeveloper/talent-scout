using System.Net.Http.Json;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Interviews;

public sealed class InterviewsControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Interviews_of_another_workspace_are_hidden()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (campaign, enrollment) = await SetupAsync(owner);
        var startsAt = DateTimeOffset.UtcNow.AddDays(1);
        await InDatabaseAsync(
            app,
            db =>
            {
                db.Interviews.Add(new Interview { EnrollmentId = enrollment, Provider = "calendly", ExternalBookingId = Guid.NewGuid().ToString(), StartsAt = startsAt, EndsAt = startsAt.AddMinutes(30) });

                return db.SaveChangesAsync();
            });

        // Act
        var own = await JsonAsync(await owner.GetAsync("/api/interviews"));
        var all = await JsonAsync(await stranger.GetAsync("/api/interviews"));
        var filtered = await JsonAsync(await stranger.GetAsync($"/api/interviews?campaignId={campaign}"));

        // Assert
        Assert.Single(own.AsArray());
        Assert.Empty(all.AsArray());
        Assert.Empty(filtered.AsArray());
    }

    [Fact]
    public async Task Interview_cannot_be_booked_for_an_enrollment_of_another_workspace()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (_, enrollment) = await SetupAsync(owner);
        var startsAt = DateTimeOffset.UtcNow.AddDays(1);

        // Act
        var response = await stranger.PostAsJsonAsync(
            "/api/interviews/bookings",
            new { enrollmentId = enrollment, provider = "calendly", externalBookingId = Guid.NewGuid().ToString(), startsAt, endsAt = startsAt.AddMinutes(30) });

        // Assert
        await response.AssertHiddenAsync();
    }
}