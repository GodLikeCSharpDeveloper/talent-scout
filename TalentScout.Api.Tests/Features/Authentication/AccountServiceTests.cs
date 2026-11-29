using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Authentication;

public sealed class AccountServiceTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Current_account_without_LinkedIn_reports_that_a_connection_is_required()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);

        // Act
        var me = await JsonAsync(await client.GetAsync("/api/auth/me"));

        // Assert
        Assert.False((bool)me["linkedInConnected"]!);
        Assert.True((bool)me["linkedInConnectionRequired"]!);
    }

    [Fact]
    public async Task Current_account_with_a_connected_LinkedIn_account_reports_the_connection()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn);

        // Act
        var me = await JsonAsync(await client.GetAsync("/api/auth/me"));

        // Assert
        Assert.True((bool)me["linkedInConnected"]!);
        Assert.False((bool)me["linkedInConnectionRequired"]!);
    }
}