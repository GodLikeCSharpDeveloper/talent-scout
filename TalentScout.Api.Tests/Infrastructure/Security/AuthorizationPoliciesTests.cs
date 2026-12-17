using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Infrastructure.Http;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Infrastructure.Security;

public sealed class AuthorizationPoliciesTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Workspace_requires_a_LinkedIn_connection_after_sign_in()
    {
        // Arrange
        await using var app = CreatePublicApi();
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);

        // Act
        var response = await client.GetAsync("/api/campaigns");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(AuthorizationPolicies.LinkedInRequiredCode, (await response.ReadProblemAsync())["code"]!.ToString());
    }

    [Fact]
    public async Task Account_setup_endpoints_are_available_before_LinkedIn_is_connected()
    {
        // Arrange
        await using var app = CreatePublicApi();
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);

        // Act
        var connections = await client.GetAsync("/api/connections");
        var realtime = await client.PostAsJsonAsync("/api/realtime/ticket", new { });
        var linkedIn = await client.PostAsJsonAsync("/api/connections/linkedin/connect", new { });

        // Assert
        Assert.Equal(HttpStatusCode.OK, connections.StatusCode);
        Assert.Equal(HttpStatusCode.OK, realtime.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, linkedIn.StatusCode);
    }

    [Fact]
    public async Task Calendly_connection_requires_a_LinkedIn_connection()
    {
        // Arrange
        await using var app = CreatePublicApi();
        await app.StartAsync();
        var (_, client) = await SignInAsync(app);

        // Act
        var response = await client.PostAsJsonAsync("/api/connections/calendly/connect", new { });

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(IntegrationStatus.Disconnected, HttpStatusCode.Forbidden)]
    [InlineData(IntegrationStatus.Connected, HttpStatusCode.OK)]
    [InlineData(IntegrationStatus.NeedsReconnect, HttpStatusCode.OK)]
    public async Task Workspace_access_follows_the_LinkedIn_connection_status(IntegrationStatus status, HttpStatusCode expected)
    {
        // Arrange
        await using var app = CreatePublicApi();
        await app.StartAsync();
        var (user, client) = await SignInAsync(app);
        await app.AddConnectionAsync(user.Id, IntegrationProvider.LinkedIn, status);

        // Act
        var response = await client.GetAsync("/api/campaigns");

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Legacy_api_key_cannot_open_the_admin_panel()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await client.GetAsync("/api/admin/users");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private TestApi CreatePublicApi()
    {
        return CreateApi(services => services.Configure<PublicApiOptions>(x => x.BaseUrl = TestConstants.PublicApiUrl));
    }
}