using System.Net;

namespace TalentScout.Api.Tests.Features.Administration.Handlers;

public sealed class GetAdminUserHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task User_details_include_connections_campaigns_and_recent_activity()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);
        var (recruiter, client) = await SignInConnectedAsync(app);
        await SetupAsync(client);

        // Act
        var detail = await JsonAsync(await admin.GetAsync($"/api/admin/users/{recruiter.Id}"));

        // Assert
        Assert.Equal(recruiter.Name, detail["user"]!["name"]!.ToString());
        Assert.Equal("LinkedIn", Assert.Single(detail["connections"]!.AsArray())!["provider"]!.ToString());
        var campaign = Assert.Single(detail["campaigns"]!.AsArray())!;
        Assert.Equal("Backend team", campaign["name"]!.ToString());
        Assert.Equal(1, (int)campaign["candidates"]!);
        Assert.Contains(detail["activity"]!.AsArray(), x => x!["action"]!.ToString() == "CampaignCreated");
    }

    [Fact]
    public async Task Unknown_user_is_not_found()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);

        // Act
        var response = await admin.GetAsync($"/api/admin/users/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}