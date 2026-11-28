using TalentScout.Api.Features.Connections;
using TalentScout.Api.Features.Realtime;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.LinkedIn;

public sealed class LinkedInAccountHealth(LinkedInAccountContext accounts, IServiceScopeFactory scopes, WorkspaceEvents events) : ILinkedInAccountHealth
{
    public async Task<LinkedInAccountRestriction?> GetAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ILinkedInAccountRestrictionRepository>().GetAsync(await accounts.GetIdAsync(ct), ct);
    }

    public async Task GuardAsync(LinkedInRestrictionScope operation, CancellationToken ct)
    {
        var restriction = await GetAsync(ct);

        if (restriction is not null && (restriction.RetryAt is null || restriction.RetryAt > DateTimeOffset.UtcNow) &&
            (restriction.Scope is LinkedInRestrictionScope.Account or LinkedInRestrictionScope.Requests || restriction.Scope == operation))
            throw new ApiException(503, restriction.Reason, restriction.RetryAt);
    }

    public async Task BlockAsync(LinkedInRestrictionScope category, string code, string reason, DateTimeOffset? retryAt, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ILinkedInAccountRestrictionRepository>().StoreAsync(
            new LinkedInAccountRestriction
            {
                AccountId = await accounts.GetIdAsync(ct), Scope = category, Code = code, Reason = reason, ObservedAt = DateTimeOffset.UtcNow, RetryAt = retryAt
            },
            ct);
        await events.ChangedAsync(["LinkedInAccountRestriction"], await OwnerAsync(ct));
    }

    public async Task ClearAsync(LinkedInRestrictionScope category, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        if (await scope.ServiceProvider.GetRequiredService<ILinkedInAccountRestrictionRepository>().ClearAsync(await accounts.GetIdAsync(ct), category, ct))
            await events.ChangedAsync(["LinkedInAccountRestriction"], await OwnerAsync(ct));
    }

    private async Task<Guid[]> OwnerAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var account = await accounts.GetIdAsync(ct);

        return await scope.ServiceProvider.GetRequiredService<IIntegrationConnectionRepository>().GetOwnerIdsAsync(IntegrationProvider.LinkedIn, account, ct);
    }
}