using System.Net;

namespace TalentScout.Api.Tests.Features.LinkedIn;

public sealed class UnipileWebhooksControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData(null, "{}", HttpStatusCode.Unauthorized)]
    [InlineData("wrong-secret", "{}", HttpStatusCode.Unauthorized)]
    [InlineData(TestConstants.WebhookSecret, "not-json", HttpStatusCode.BadRequest)]
    [InlineData(TestConstants.WebhookSecret, "null", HttpStatusCode.BadRequest)]
    public async Task Form_content_type_does_not_bypass_authentication_or_accept_malformed_JSON(string? secret, string body, HttpStatusCode expected)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        using var request = UnipileWebhookRequest(body, "application/x-www-form-urlencoded", secret);

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }
}