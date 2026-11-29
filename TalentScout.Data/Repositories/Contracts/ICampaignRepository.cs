using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface ICampaignRepository
{
    Task<Campaign?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<bool> ExistsAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<List<Campaign>> GetPageAsync(Guid ownerId, int skip, int take, CancellationToken ct);
    Task ReloadAsync(Campaign campaign, CancellationToken ct, Guid? ownerId = null);
    void Add(Campaign campaign);
    Task<Guid?> GetOwnerIdAsync(Guid id, CancellationToken ct);
}