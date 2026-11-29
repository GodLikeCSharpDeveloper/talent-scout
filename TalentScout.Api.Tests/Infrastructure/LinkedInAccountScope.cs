using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class LinkedInAccountScope : IAsyncDisposable
{
    private readonly AsyncServiceScope scope;

    private LinkedInAccountScope(AsyncServiceScope scope)
    {
        this.scope = scope;
    }

    public IServiceProvider Services => scope.ServiceProvider;

    public ILinkedInAccountHealth Health => Services.GetRequiredService<ILinkedInAccountHealth>();

    public async ValueTask DisposeAsync()
    {
        await ClearRestrictionsAsync();
        await scope.DisposeAsync();
    }

    public static async Task<LinkedInAccountScope> CreateAsync(TestApi app, string accountId = TestConstants.LinkedInAccountId)
    {
        var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LinkedInAccountContext>().SelectExternalAsync(accountId, CancellationToken.None);
        var account = new LinkedInAccountScope(scope);
        await account.ClearRestrictionsAsync();

        return account;
    }

    public async Task ClearRestrictionsAsync()
    {
        foreach (var restriction in Enum.GetValues<LinkedInRestrictionScope>())
            await Health.ClearAsync(restriction, CancellationToken.None);
    }
}