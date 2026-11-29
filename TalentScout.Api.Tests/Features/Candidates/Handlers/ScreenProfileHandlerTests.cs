using System.Net;
using System.Net.Http.Json;
using Ardalis.Result;

namespace TalentScout.Api.Tests.Features.Candidates.Handlers;

public sealed class ScreenProfileHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Repeated_screening_never_sends_a_message()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);

        // Act
        var first = await ScreenProfileAsync(client, enrollment);
        var second = await ScreenProfileAsync(client, enrollment);

        // Assert
        Assert.Equal("Screened", first);
        Assert.Equal("Screened", second);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Profile_that_does_not_meet_requirements_is_rejected()
    {
        // Arrange
        await using var app = CreateApi();
        app.Ai.MeetsRequirements = false;
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);

        // Act
        var status = await ScreenProfileAsync(client, enrollment);

        // Assert
        Assert.Equal("Rejected", status);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Background_step_screens_a_found_profile_without_sending_a_message()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);

        // Act
        var result = await AdvanceAsync(app, enrollment);

        // Assert
        Assert.Equal(ResultStatus.Ok, result!.Status);
        Assert.Equal("Screened", await GetStatusAsync(client, enrollment));
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Reassessment_replaces_a_rejected_result_using_current_campaign_settings_while_paused()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        app.Ai.MeetsRequirements = false;
        await ScreenProfileAsync(client, enrollment);
        await client.SetCampaignStatusAsync(campaign, "Paused");
        await UpdateCampaignSettingsAsync(client, campaign);
        app.Ai.MeetsRequirements = true;

        // Act
        var result = await JsonAsync(await client.PostEnrollmentCommandAsync(enrollment, "rescreen-profile"));

        // Assert
        Assert.Equal("Screened", result["status"]!.ToString());
        Assert.Equal(2, app.Ai.AssessmentCalls);
        Assert.Equal("Updated requirements", app.Ai.LastVacancy!.Requirements);
        Assert.Equal("Updated instructions", app.Ai.LastVacancy.SystemPrompt);
        Assert.Empty(app.LinkedIn.Sent);
    }

    [Fact]
    public async Task Screening_after_reassessment_keeps_the_reassessed_result()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        app.Ai.MeetsRequirements = false;
        await ScreenProfileAsync(client, enrollment);
        await client.SetCampaignStatusAsync(campaign, "Paused");
        app.Ai.MeetsRequirements = true;
        (await client.PostEnrollmentCommandAsync(enrollment, "rescreen-profile")).EnsureSuccessStatusCode();
        await client.SetCampaignStatusAsync(campaign, "Active");

        // Act
        var status = await ScreenProfileAsync(client, enrollment);

        // Assert
        Assert.Equal("Screened", status);
        Assert.Equal(2, app.Ai.AssessmentCalls);
    }

    [Fact]
    public async Task Reassessment_does_not_reset_started_outreach()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client, false);
        await ScreenProfileAsync(client, enrollment);
        (await client.PostAsJsonAsync($"/api/campaigns/{campaign}/outreach/start", new { enrollmentIds = new[] { enrollment } })).EnsureSuccessStatusCode();

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "rescreen-profile");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, app.Ai.AssessmentCalls);
    }

    [Fact]
    public async Task Reassessment_is_rejected_for_a_stopped_campaign()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client, false);
        await ScreenProfileAsync(client, enrollment);
        await client.SetCampaignStatusAsync(campaign, "Stopped");

        // Act
        var response = await client.PostEnrollmentCommandAsync(enrollment, "rescreen-profile");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Screened", await GetStatusAsync(client, enrollment));
        Assert.Equal(1, app.Ai.AssessmentCalls);
    }

    private static async Task UpdateCampaignSettingsAsync(HttpClient client, Guid campaign)
    {
        (await client.PutAsJsonAsync(
            $"/api/campaigns/{campaign}",
            new
            {
                name = "Updated", jobTitle = "Developer", description = "Build APIs", requirements = "Updated requirements", searchQuery = "C#",
                location = "Europe", recruiter = "Recruiter", minimumFitScore = 0.4m, systemPrompt = "Updated instructions"
            })).EnsureSuccessStatusCode();
    }
}