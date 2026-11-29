using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Repositories;

public sealed class CampaignRepository(AppDbContext db) : ICampaignRepository
{
    public async Task<Campaign?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return await Query(ownerId).SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AnyAsync(x => x.Id == id, ct);
    }

    public Task<List<Campaign>> GetPageAsync(Guid ownerId, int skip, int take, CancellationToken ct)
    {
        return db.Campaigns.AsNoTracking().Where(x => x.OwnerId == ownerId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    }

    public Task ReloadAsync(Campaign campaign, CancellationToken ct, Guid? ownerId = null)
    {
        return db.Entry(campaign).ReloadAsync(ct);
    }

    public Task<Guid?> GetOwnerIdAsync(Guid id, CancellationToken ct)
    {
        return db.Campaigns.Where(x => x.Id == id).Select(x => (Guid?)x.OwnerId).SingleOrDefaultAsync(ct);
    }

    public void Add(Campaign campaign)
    {
        db.Campaigns.Add(campaign);
    }

    private IQueryable<Campaign> Query(Guid? ownerId)
    {
        return db.Campaigns.Where(x => ownerId == null || x.OwnerId == ownerId);
    }
}