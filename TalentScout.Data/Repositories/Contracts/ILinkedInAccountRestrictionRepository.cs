using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface ILinkedInAccountRestrictionRepository
{
    Task<LinkedInAccountRestriction?> GetAsync(string accountId, CancellationToken ct);
    Task StoreAsync(LinkedInAccountRestriction restriction, CancellationToken ct);
    Task<bool> ClearAsync(string accountId, LinkedInRestrictionScope scope, CancellationToken ct);
}