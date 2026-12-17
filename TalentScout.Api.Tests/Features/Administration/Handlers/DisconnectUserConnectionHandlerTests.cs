using System.Net;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Administration.Handlers;

public sealed class DisconnectUserConnectionHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Administrator_disconnects_the_LinkedIn_account_of_a_recruiter()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);
        var (recruiter, client) = await SignInAsync(app);
        var connection = await app.AddConnectionAsync(recruiter.Id, IntegrationProvider.LinkedIn);

        // Act
        var response = await admin.PostAsync($"/api/admin/connections/{connection.Id}/disconnect", null);

        // Assert
        response.EnsureSuccessStatusCode();
        Assert.Equal(IntegrationStatus.Disconnected, (await app.FindConnectionAsync(connection.Id)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/campaigns")).StatusCode);
        var action = Assert.Single(await app.AdminActionsForAsync(recruiter.Id));
        Assert.Equal("ConnectionDisconnected", action.Action);
        Assert.Equal("LinkedIn: LinkedIn account", action.Details);
    }

    [Fact]
    public async Task Unknown_connection_is_not_found()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);

        // Act
        var response = await admin.PostAsync($"/api/admin/connections/{Guid.NewGuid()}/disconnect", null);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}