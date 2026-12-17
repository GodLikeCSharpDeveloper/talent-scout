using System.Net;
using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Pipeline;

public sealed class PipelineControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("GET", "/api/campaigns/{0}/candidates", null)]
    [InlineData("GET", "/api/campaigns/{0}/candidates/page", null)]
    public async Task Campaign_pipeline_of_another_workspace_is_hidden(string method, string path, string? body)
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (campaign, _) = await SetupAsync(owner);

        // Act
        var response = await stranger.SendJsonAsync(method, string.Format(path, campaign), body);

        // Assert
        await response.AssertHiddenAsync();
    }

    [Theory]
    [InlineData("GET", "/api/enrollments/{0}", null)]
    [InlineData("POST", "/api/enrollments/{0}/review", "{\"decision\":\"Interested\",\"reason\":\"Taken\"}")]
    public async Task Enrollment_of_another_workspace_is_hidden(string method, string path, string? body)
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (_, enrollment) = await SetupAsync(owner);

        // Act
        var response = await stranger.SendJsonAsync(method, string.Format(path, enrollment), body);

        // Assert
        await response.AssertHiddenAsync();
    }

    [Theory]
    [InlineData("outreach/start")]
    [InlineData("outreach/exclude")]
    [InlineData("interview-invitations/approve")]
    [InlineData("interview-invitations/reject")]
    public async Task Decisions_about_enrollments_of_another_workspace_are_rejected(string command)
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var foreign = await SetupAsync(owner);
        var own = await SetupAsync(stranger);
        var request = new { enrollmentIds = new[] { foreign.Enrollment } };

        // Act
        var foreignCampaign = await stranger.PostAsJsonAsync($"/api/campaigns/{foreign.Campaign}/{command}", request);
        var ownCampaign = await stranger.PostAsJsonAsync($"/api/campaigns/{own.Campaign}/{command}", request);

        // Assert
        await foreignCampaign.AssertHiddenAsync();
        Assert.Equal(HttpStatusCode.NotFound, ownCampaign.StatusCode);
    }

    [Fact]
    public async Task Candidate_of_another_workspace_cannot_be_enrolled()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        await SetupAsync(owner);
        var candidateId = Assert.Single((await JsonAsync(await owner.GetAsync("/api/candidates"))).AsArray())!["id"]!.ToString();
        var (campaign, _) = await SetupAsync(stranger);

        // Act
        var response = await stranger.PostAsJsonAsync($"/api/campaigns/{campaign}/candidates", new { candidateId });

        // Assert
        await response.AssertHiddenAsync();
    }
}