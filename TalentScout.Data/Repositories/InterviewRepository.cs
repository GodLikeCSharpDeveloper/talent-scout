using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Repositories;

public sealed class InterviewRepository(AppDbContext db) : IInterviewRepository
{
    public Task<Interview?> FindForEnrollmentAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AsNoTracking().SingleOrDefaultAsync(x => x.EnrollmentId == enrollmentId, ct);
    }

    public Task<Interview?> FindBookingAsync(string provider, string externalId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).SingleOrDefaultAsync(x => x.Provider == provider && x.ExternalBookingId == externalId, ct);
    }

    public Task<bool> ExistsForEnrollmentAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AnyAsync(x => x.EnrollmentId == enrollmentId, ct);
    }

    public Task<List<Interview>> GetPageAsync(Guid? campaignId, int skip, int take, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AsNoTracking().Where(x => campaignId == null || db.Enrollments.Any(e => e.Id == x.EnrollmentId && e.CampaignId == campaignId))
            .OrderBy(x => x.StartsAt).ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    }

    public void Add(Interview interview)
    {
        db.Interviews.Add(interview);
    }

    private IQueryable<Interview> Query(Guid? ownerId)
    {
        return db.Interviews.Where(x => ownerId == null || db.Enrollments.Any(e => e.Id == x.EnrollmentId && e.Campaign.OwnerId == ownerId));
    }
}