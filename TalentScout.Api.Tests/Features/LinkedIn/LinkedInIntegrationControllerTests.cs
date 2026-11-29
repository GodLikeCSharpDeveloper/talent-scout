using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.LinkedIn;

namespace TalentScout.Api.Tests.Features.LinkedIn;

public sealed class LinkedInIntegrationControllerTests
{
    [Fact]
    public async Task Manual_webhook_registration_route_is_not_exposed()
    {
        // Arrange
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(LinkedInIntegrationController).Assembly);
        await using var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.PutAsync("/api/integrations/linkedin/webhook", null);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}