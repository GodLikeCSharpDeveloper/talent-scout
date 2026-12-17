namespace TalentScout.Api.Tests.Features.Audit;

public sealed class AuditControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData("GET", "/api/campaigns/{0}/events", null)]
    public async Task Audit_events_of_another_workspace_are_hidden(string method, string path, string? body)
    {
        // Arrange
        await using var app = CreateApi();
        var (_, owner) = await SignInConnectedAsync(app, "Owner");
        var (_, stranger) = await SignInConnectedAsync(app, "Stranger");
        var (campaign, _) = await SetupAsync(owner);

        // Act
        var response = await stranger.SendJsonAsync(method, string.Format(path, campaign), body);

        // Assert
        await response.AssertHiddenAsync();
    }
}