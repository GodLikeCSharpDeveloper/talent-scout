using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Shared;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Connections;

public sealed class CalendlySessionTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Concurrent_requests_with_an_expired_token_rotate_the_refresh_token_once()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var connection = await AddExpiredConnectionAsync(app);

        // Act
        var tokens = await Task.WhenAll(AccessTokenAsync(app, connection.Id), AccessTokenAsync(app, connection.Id), AccessTokenAsync(app, connection.Id));

        // Assert
        Assert.All(tokens, token => Assert.Equal(FakeCalendlyOAuthProvider.SecondAccessToken, token));
        Assert.Equal(1, calendly.Refreshes);
    }

    [Fact]
    public async Task Rejected_refresh_requires_reconnect_and_drops_the_stored_tokens()
    {
        // Arrange
        await using var calendly = await FakeCalendlyOAuthProvider.StartAsync();
        await using var app = CreateApi(calendly.Configure);
        await app.StartAsync();
        var connection = await AddExpiredConnectionAsync(app);
        calendly.DenyRefresh = true;

        // Act
        var exception = await Record.ExceptionAsync(() => AccessTokenAsync(app, connection.Id));

        // Assert
        Assert.IsType<ApiException>(exception);
        var stored = await app.FindConnectionAsync(connection.Id);
        Assert.Equal(IntegrationStatus.NeedsReconnect, stored.Status);
        Assert.Null(stored.ProtectedAccessToken);
        Assert.Null(stored.ProtectedRefreshToken);
    }

    private static async Task<IntegrationConnection> AddExpiredConnectionAsync(TestApi app)
    {
        var owner = await app.AddUserAsync();
        var (accessToken, refreshToken) = await InScopeAsync(
            app,
            services =>
            {
                var session = services.GetRequiredService<CalendlySession>();

                return Task.FromResult((session.Protect(FakeCalendlyOAuthProvider.FirstAccessToken), session.Protect(FakeCalendlyOAuthProvider.FirstRefreshToken)));
            });

        return await app.AddConnectionAsync(
            owner.Id,
            IntegrationProvider.Calendly,
            configure: x =>
            {
                x.ProtectedAccessToken = accessToken;
                x.ProtectedRefreshToken = refreshToken;
                x.TokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            });
    }

    private static Task<string> AccessTokenAsync(TestApi app, Guid connectionId)
    {
        return InScopeAsync(
            app,
            services =>
            {
                var session = services.GetRequiredService<CalendlySession>();
                session.ConnectionId = connectionId;

                return session.GetAccessTokenAsync(CancellationToken.None);
            });
    }
}