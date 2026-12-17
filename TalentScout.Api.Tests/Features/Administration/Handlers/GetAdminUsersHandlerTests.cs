using System.Net;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Tests.Features.Administration.Handlers;

public sealed class GetAdminUsersHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Users_list_shows_activity_and_account_status()
    {
        // Arrange
        await using var app = CreateApi();
        var (administrator, admin) = await SignInAdminAsync(app);
        var (recruiter, client) = await SignInConnectedAsync(app);
        await SetupAsync(client);

        // Act
        var users = (await JsonAsync(await admin.GetAsync("/api/admin/users"))).AsArray();

        // Assert
        var row = users.Single(x => x!["id"]!.ToString() == recruiter.Id.ToString())!;
        Assert.Equal(1, (int)row["campaigns"]!);
        Assert.Equal(1, (int)row["activeCampaigns"]!);
        Assert.Equal(1, (int)row["candidates"]!);
        Assert.Equal(1, (int)row["activeSessions"]!);
        Assert.Equal("Connected", row["linkedInStatus"]!.ToString());
        Assert.NotNull(row["lastSignInAt"]);
        Assert.False((bool)row["isAdmin"]!);
        Assert.DoesNotContain(users, x => x!["id"]!.ToString() == DatabaseDefaults.LegacyOwner.ToString());
        Assert.DoesNotContain(users, x => x!["id"]!.ToString() == administrator.Id.ToString());
    }

    [Fact]
    public async Task Recruiter_marked_as_admin_in_the_database_still_cannot_open_the_panel()
    {
        // Arrange
        await using var app = CreateApi();
        var (recruiter, client) = await SignInConnectedAsync(app);
        await app.UpdateUserAsync(recruiter.Id, x => x.IsAdmin = true);

        // Act
        var response = await client.GetAsync("/api/admin/users");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Users_list_is_forbidden_for_a_recruiter()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, client) = await SignInConnectedAsync(app);

        // Act
        var response = await client.GetAsync("/api/admin/users");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}