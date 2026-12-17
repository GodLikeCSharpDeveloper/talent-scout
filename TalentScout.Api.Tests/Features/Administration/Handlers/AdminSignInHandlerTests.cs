using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Administration;

namespace TalentScout.Api.Tests.Features.Administration.Handlers;

public sealed class AdminSignInHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Administrator_signs_in_with_the_configured_login_and_password()
    {
        // Arrange
        await using var app = CreateApi();
        using var anonymous = app.CreateClient();

        // Act
        var response = await anonymous.PostAsJsonAsync("/api/admin/login", new { login = TestConstants.AdminLogin, password = TestConstants.AdminPassword });

        // Assert
        var session = await JsonAsync(response);
        Assert.True(DateTimeOffset.Parse(session["expiresAt"]!.ToString()) < DateTimeOffset.UtcNow.AddHours(9));
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session["sessionToken"]!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/users")).StatusCode);
        var me = await JsonAsync(await client.GetAsync("/api/auth/me"));
        Assert.True((bool)me["isAdmin"]!);
        Assert.Equal(TestConstants.AdminLogin, me["name"]!.ToString());
    }

    [Theory]
    [InlineData("Admin", "wrong password")]
    [InlineData("admin", "correct horse battery staple")]
    [InlineData("Other", "correct horse battery staple")]
    [InlineData("", "")]
    public async Task Wrong_login_or_password_is_rejected(string login, string password)
    {
        // Arrange
        await using var app = CreateApi();
        using var anonymous = app.CreateClient();

        // Act
        var response = await anonymous.PostAsJsonAsync("/api/admin/login", new { login, password });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("sessionToken", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Repeated_attempts_are_rate_limited()
    {
        // Arrange
        await using var app = CreateApi();
        using var anonymous = app.CreateClient();
        for (var attempt = 0; attempt < 5; attempt++)
            await anonymous.PostAsJsonAsync("/api/admin/login", new { login = "Admin", password = "guess" + attempt });

        // Act
        var response = await anonymous.PostAsJsonAsync("/api/admin/login", new { login = TestConstants.AdminLogin, password = TestConstants.AdminPassword });

        // Assert
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Sign_in_is_rejected_when_no_administrator_is_configured()
    {
        // Arrange
        await using var app = CreateApi(services => services.Configure<AdministrationOptions>(x => x.Login = ""));
        using var anonymous = app.CreateClient();

        // Act
        var response = await anonymous.PostAsJsonAsync("/api/admin/login", new { login = "", password = "" });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Session_of_a_renamed_administrator_loses_access()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, client) = await SignInAdminAsync(app);
        await using var renamed = app.WithWebHostBuilder(builder => builder.UseSetting("Administration:Login", "NewAdmin"));
        using var renamedClient = renamed.CreateClient();
        renamedClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        // Act
        var response = await renamedClient.GetAsync("/api/admin/users");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Administrator_session_cannot_use_the_recruiter_workspace()
    {
        // Arrange
        await using var app = CreateApi();
        var (_, client) = await SignInAdminAsync(app);

        // Act
        var response = await client.GetAsync("/api/campaigns");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}