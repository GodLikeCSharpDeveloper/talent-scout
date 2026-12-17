using System.Net;

namespace TalentScout.Api.Tests.Infrastructure.Security;

public sealed class SessionAuthenticationHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Api_requires_a_key()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        client.DefaultRequestHeaders.Remove("X-Api-Key");

        // Act
        var response = await client.GetAsync("/api/campaigns");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Health_check_is_available_without_a_key()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        client.DefaultRequestHeaders.Remove("X-Api-Key");

        // Act
        var response = await client.GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Session_of_a_disabled_user_is_rejected()
    {
        // Arrange
        await using var app = CreateApi();
        var (user, client) = await SignInConnectedAsync(app);
        await app.UpdateUserAsync(user.Id, x => x.DisabledAt = DateTimeOffset.UtcNow);

        // Act
        var response = await client.GetAsync("/api/campaigns");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}