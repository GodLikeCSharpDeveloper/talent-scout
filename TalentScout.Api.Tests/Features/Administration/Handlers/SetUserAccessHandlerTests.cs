using System.Net;
using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Administration.Handlers;

public sealed class SetUserAccessHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Disabled_user_is_signed_out_and_cannot_use_the_api()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);
        var (recruiter, client) = await SignInConnectedAsync(app);

        // Act
        var response = await admin.PutAsJsonAsync($"/api/admin/users/{recruiter.Id}/access", new { enabled = false, reason = "Left the company" });

        // Assert
        response.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/campaigns")).StatusCode);
        var user = await app.FindUserAsync(recruiter.Id);
        Assert.NotNull(user.DisabledAt);
        Assert.Equal("Left the company", user.DisabledReason);
        var action = Assert.Single(await app.AdminActionsForAsync(recruiter.Id));
        Assert.Equal("UserDisabled", action.Action);
        Assert.Equal("Left the company", action.Details);
    }

    [Fact]
    public async Task Enabled_user_can_sign_in_again()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);
        var (recruiter, _) = await SignInConnectedAsync(app);
        (await admin.PutAsJsonAsync($"/api/admin/users/{recruiter.Id}/access", new { enabled = false })).EnsureSuccessStatusCode();

        // Act
        var response = await admin.PutAsJsonAsync($"/api/admin/users/{recruiter.Id}/access", new { enabled = true });

        // Assert
        response.EnsureSuccessStatusCode();
        using var client = await CreateSessionClientAsync(app, recruiter.Id);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/campaigns")).StatusCode);
        Assert.Null((await app.FindUserAsync(recruiter.Id)).DisabledAt);
        Assert.Equal(["UserDisabled", "UserEnabled"], (await app.AdminActionsForAsync(recruiter.Id)).Select(x => x.Action));
    }

    [Fact]
    public async Task Administrator_account_cannot_be_disabled_from_the_panel()
    {
        // Arrange
        await using var app = CreateApi();
        var (admin, client) = await SignInAdminAsync(app);

        // Act
        var response = await client.PutAsJsonAsync($"/api/admin/users/{admin.Id}/access", new { enabled = false });

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null((await app.FindUserAsync(admin.Id)).DisabledAt);
    }

    [Fact]
    public async Task Too_long_reason_is_rejected()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);
        var (recruiter, _) = await SignInConnectedAsync(app);

        // Act
        var response = await admin.PutAsJsonAsync($"/api/admin/users/{recruiter.Id}/access", new { enabled = false, reason = new string('x', 501) });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await app.FindUserAsync(recruiter.Id)).DisabledAt);
    }
}