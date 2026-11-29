using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Features.LinkedIn.Handlers;

public sealed class GetLinkedInIntegrationStatusHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Status_reports_the_current_account_restriction()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await account.Health.BlockAsync(LinkedInRestrictionScope.Invitations, "errors/cannot_resend_yet", "Invitation limit", DateTimeOffset.UtcNow.AddHours(1), CancellationToken.None);

        // Act
        var status = await JsonAsync(await client.GetAsync("/api/integrations/linkedin"));

        // Assert
        Assert.Equal("Invitations", status["accountRestriction"]!["scope"]!.ToString());
    }
}