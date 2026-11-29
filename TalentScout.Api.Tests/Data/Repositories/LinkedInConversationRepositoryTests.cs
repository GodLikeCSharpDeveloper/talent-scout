using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Tests.Data.Repositories;

public sealed class LinkedInConversationRepositoryTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Deferral_does_not_shorten_an_existing_cooldown()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var enrollment = await SynchronizedEnrollmentAsync(client);
        await InDatabaseAsync(
            app,
            db => db.LinkedInConversations.Where(x => x.EnrollmentId == enrollment)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextSynchronizationAt, DateTimeOffset.UtcNow.AddMinutes(-1))));
        var next = DateTimeOffset.UtcNow.AddHours(1);
        await DeferAsync(app, enrollment, next, "Choose a connected account.");

        // Act
        await DeferAsync(app, enrollment, next.AddMinutes(-10), "Deferred again.");

        // Assert
        var row = await ConversationAsync(app, enrollment);
        Assert.InRange(row.NextSynchronizationAt!.Value, next.AddSeconds(-1), next.AddSeconds(1));
        Assert.Equal("Deferred again.", row.SynchronizationError);
        var due = await InScopeAsync(app, services => services.GetRequiredService<ILinkedInConversationRepository>().GetSynchronizationIdsAsync(null, 10000, CancellationToken.None));
        Assert.DoesNotContain(enrollment, due);
    }

    [Fact]
    public async Task Deferral_does_not_overwrite_an_active_lease()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var enrollment = await SynchronizedEnrollmentAsync(client);
        var next = DateTimeOffset.UtcNow.AddHours(1);
        await DeferAsync(app, enrollment, next, "Deferred again.");
        await InDatabaseAsync(
            app,
            db => db.LinkedInConversations.Where(x => x.EnrollmentId == enrollment)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.SynchronizationLeaseUntil, DateTimeOffset.UtcNow.AddMinutes(5))));

        // Act
        await DeferAsync(app, enrollment, next.AddDays(1), "Must not overwrite an active lease.");

        // Assert
        var row = await ConversationAsync(app, enrollment);
        Assert.Equal("Deferred again.", row.SynchronizationError);
        Assert.InRange(row.NextSynchronizationAt!.Value, next.AddSeconds(-1), next.AddSeconds(1));
    }

    private static async Task<Guid> SynchronizedEnrollmentAsync(HttpClient client)
    {
        var (_, enrollment) = await SetupAsync(client);
        await client.SynchronizeAsync(enrollment);

        return enrollment;
    }

    private static Task DeferAsync(TestApi app, Guid enrollment, DateTimeOffset next, string error)
    {
        return InScopeAsync(app, services => services.GetRequiredService<ILinkedInConversationRepository>().DeferSynchronizationAsync(enrollment, next, error, CancellationToken.None));
    }

    private static Task<LinkedInConversation> ConversationAsync(TestApi app, Guid enrollment)
    {
        return InDatabaseAsync(app, db => db.LinkedInConversations.AsNoTracking().SingleAsync(x => x.EnrollmentId == enrollment));
    }
}