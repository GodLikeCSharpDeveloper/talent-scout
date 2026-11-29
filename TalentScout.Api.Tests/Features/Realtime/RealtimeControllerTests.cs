using System.Net;

namespace TalentScout.Api.Tests.Features.Realtime;

public sealed class RealtimeControllerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Ticket_requires_an_authenticated_caller()
    {
        // Arrange
        await using var app = CreateApi();
        using var anonymous = app.CreateClient();

        // Act
        var response = await anonymous.PostAsync("/api/realtime/ticket", null);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}