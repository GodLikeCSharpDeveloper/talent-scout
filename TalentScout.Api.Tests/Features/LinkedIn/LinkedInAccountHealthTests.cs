using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.LinkedIn;

public sealed class LinkedInAccountHealthTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Restriction_recorded_for_one_campaign_account_does_not_affect_another_campaign_account()
    {
        // Arrange
        await using var app = CreateApi();
        await app.StartAsync();
        using var restrictedScope = await SelectCampaignAccountAsync(app);
        using var otherScope = await SelectCampaignAccountAsync(app);
        var restrictedHealth = restrictedScope.ServiceProvider.GetRequiredService<ILinkedInAccountHealth>();
        var otherHealth = otherScope.ServiceProvider.GetRequiredService<ILinkedInAccountHealth>();

        // Act
        await restrictedHealth.BlockAsync(LinkedInRestrictionScope.Invitations, "test-limit", "Invitation limit", DateTimeOffset.UtcNow.AddHours(1), CancellationToken.None);

        // Assert
        Assert.Equal("test-limit", (await restrictedHealth.GetAsync(CancellationToken.None))!.Code);
        Assert.Null(await otherHealth.GetAsync(CancellationToken.None));
    }

    private static async Task<IServiceScope> SelectCampaignAccountAsync(TestApi app)
    {
        var owner = await app.AddUserAsync();
        var connection = await app.AddConnectionAsync(owner.Id, IntegrationProvider.LinkedIn);
        var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<LinkedInAccountContext>()
            .SelectCampaignAsync(new Campaign { OwnerId = owner.Id, LinkedInConnectionId = connection.Id }, CancellationToken.None);

        return scope;
    }
}