using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Repositories;

public sealed class SearchBatchRepository(AppDbContext db) : ISearchBatchRepository
{
    public void Add(CandidateSearchBatch batch)
    {
        db.SearchBatches.Add(batch);
    }

    public async Task<CandidateSearchBatch?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return await Query(ownerId).SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<int> CountEnrollmentsAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return db.Enrollments.CountAsync(x => x.SearchBatchId == id, ct);
    }

    public Task<List<CandidateSearchBatch>> GetPageAsync(Guid campaignId, int skip, int take, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AsNoTracking().Where(x => x.CampaignId == campaignId).OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    }

    private IQueryable<CandidateSearchBatch> Query(Guid? ownerId)
    {
        return db.SearchBatches.Where(x => ownerId == null || db.Campaigns.Any(c => c.Id == x.CampaignId && c.OwnerId == ownerId));
    }
}