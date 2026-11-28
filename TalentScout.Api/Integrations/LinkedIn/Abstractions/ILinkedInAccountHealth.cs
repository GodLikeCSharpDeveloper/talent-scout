using TalentScout.Data.Entities;

namespace TalentScout.Api.Integrations.LinkedIn.Abstractions;

public interface ILinkedInAccountHealth
{
    Task<LinkedInAccountRestriction?> GetAsync(CancellationToken ct);
    Task GuardAsync(LinkedInRestrictionScope operation, CancellationToken ct);
    Task BlockAsync(LinkedInRestrictionScope scope, string code, string reason, DateTimeOffset? retryAt, CancellationToken ct);
    Task ClearAsync(LinkedInRestrictionScope scope, CancellationToken ct);
}