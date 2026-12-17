using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Administration.Handlers;

public sealed class GetAdminActionsHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Journal_lists_actions_newest_first_with_names()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, admin) = await SignInAdminAsync(app);
        var (recruiter, _) = await SignInAsync(app, "Recruiter");
        (await admin.PutAsJsonAsync($"/api/admin/users/{recruiter.Id}/access", new { enabled = false })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/admin/users/{recruiter.Id}/access", new { enabled = true })).EnsureSuccessStatusCode();

        // Act
        var actions = (await JsonAsync(await admin.GetAsync("/api/admin/actions?pageSize=2"))).AsArray();

        // Assert
        Assert.Equal(["UserEnabled", "UserDisabled"], actions.Select(x => x!["action"]!.ToString()));
        Assert.All(actions, x => Assert.Equal("Admin", x!["actorName"]!.ToString()));
        Assert.All(actions, x => Assert.Equal("Recruiter", x!["targetName"]!.ToString()));
    }
}