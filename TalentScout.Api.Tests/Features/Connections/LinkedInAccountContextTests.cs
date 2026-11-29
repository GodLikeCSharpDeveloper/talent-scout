using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Shared;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.Connections;

public sealed class LinkedInAccountContextTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Campaign_selections_in_separate_scopes_do_not_leak_between_campaigns()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        var first = await AddCampaignConnectionAsync(app);
        var second = await AddCampaignConnectionAsync(app);
        using var firstScope = app.Services.CreateScope();
        using var secondScope = app.Services.CreateScope();
        var firstContext = firstScope.ServiceProvider.GetRequiredService<LinkedInAccountContext>();
        var secondContext = secondScope.ServiceProvider.GetRequiredService<LinkedInAccountContext>();

        // Act
        await firstContext.SelectCampaignAsync(first.Campaign, CancellationToken.None);
        await secondContext.SelectCampaignAsync(second.Campaign, CancellationToken.None);

        // Assert
        Assert.Equal(first.Connection.ExternalId, await firstContext.GetIdAsync(CancellationToken.None));
        Assert.Equal(second.Connection.ExternalId, await secondContext.GetIdAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Selecting_a_known_external_account_uses_that_account()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        var owner = await app.AddUserAsync();
        var connection = await app.AddConnectionAsync(owner.Id, IntegrationProvider.LinkedIn);
        using var scope = app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LinkedInAccountContext>();

        // Act
        await context.SelectExternalAsync(connection.ExternalId, CancellationToken.None);

        // Assert
        Assert.Equal(connection.ExternalId, await context.GetIdAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(IntegrationStatus.Disconnected)]
    [InlineData(IntegrationStatus.NeedsReconnect)]
    public async Task Campaign_whose_account_is_not_connected_cannot_be_selected(IntegrationStatus status)
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        var owner = await app.AddUserAsync();
        var connection = await app.AddConnectionAsync(owner.Id, IntegrationProvider.LinkedIn, status);
        using var scope = app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LinkedInAccountContext>();

        // Act
        var exception = await Record.ExceptionAsync(() => context.SelectCampaignAsync(new Campaign { OwnerId = owner.Id, LinkedInConnectionId = connection.Id }, CancellationToken.None));

        // Assert
        Assert.Equal(409, Assert.IsType<ApiException>(exception).Status);
    }

    private static async Task<(Campaign Campaign, IntegrationConnection Connection)> AddCampaignConnectionAsync(TestApi app)
    {
        var owner = await app.AddUserAsync();
        var connection = await app.AddConnectionAsync(owner.Id, IntegrationProvider.LinkedIn);

        return (new Campaign { OwnerId = owner.Id, LinkedInConnectionId = connection.Id }, connection);
    }
}