using System.Net;
using System.Net.Http.Json;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Shared;

namespace TalentScout.Api.Tests.Features.LinkedIn.Handlers;

public sealed class SendConnectionRequestHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Theory]
    [InlineData(ConnectionInvitationStatus.Declined)]
    [InlineData(null)]
    public async Task Declined_or_unexplained_missing_requests_cannot_be_resent(ConnectionInvitationStatus? providerStatus)
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await AdvanceAsync(app, enrollment);
        await app.SynchronizeInvitationStatusAsync(client, enrollment, providerStatus);

        // Act
        var response = await client.PostAsJsonAsync($"/api/enrollments/{enrollment}/linkedin/connection-request", new { generateNote = true });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(app.LinkedIn.Invitations);
    }

    [Fact]
    public async Task Long_generated_note_is_rejected_before_any_invitation()
    {
        // Arrange
        await using var app = CreateApi();
        app.LinkedIn.ContactStatus = new LinkedInContactStatus(false, false, false);
        app.Ai.ConnectionNote = new string('x', 201);
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var error = await Record.ExceptionAsync(() => AdvanceAsync(app, enrollment));

        // Assert
        Assert.Equal(502, Assert.IsType<ApiException>(error).Status);
        Assert.Empty(app.LinkedIn.Invitations);
        Assert.Empty(app.LinkedIn.Sent);
    }
}