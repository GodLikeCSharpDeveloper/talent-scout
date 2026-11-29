using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Tests.Infrastructure;

public static class ConnectionTestExtensions
{
    public static HttpClient CreateAnonymousClient(this TestApi app)
    {
        return app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public static async Task<ApplicationUser> AddUserAsync(this TestApi app, string name = "Recruiter")
    {
        var user = new ApplicationUser { LinkedInSubject = "subject-" + Guid.NewGuid().ToString("N"), Name = name };
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        return user;
    }

    public static async Task<IntegrationConnection> AddConnectionAsync(
        this TestApi app,
        Guid ownerId,
        IntegrationProvider provider,
        IntegrationStatus status = IntegrationStatus.Connected,
        string? externalId = null,
        Action<IntegrationConnection>? configure = null)
    {
        var connection = new IntegrationConnection
        {
            OwnerId = ownerId, Provider = provider, Status = status,
            ExternalId = externalId ?? provider.ToString().ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N"), Name = provider + " account"
        };
        configure?.Invoke(connection);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.IntegrationConnections.Add(connection);
        await db.SaveChangesAsync();

        return connection;
    }

    public static async Task<IntegrationConnection> FindConnectionAsync(this TestApi app, Guid id)
    {
        using var scope = app.Services.CreateScope();

        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().IntegrationConnections.FindAsync(id))!;
    }
}