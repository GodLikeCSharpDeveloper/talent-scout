using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Persistence;

public sealed class WorkspaceChangeInterceptor(IWorkspaceChangePublisher events) : SaveChangesInterceptor
{
    private string[] changed = [];
    private HashSet<Guid> owners = [];

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        changed = [];
        owners = [];

        if (eventData.Context is not AppDbContext db)
            return result;

        var entries = db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        changed = entries.Select(e => e.Metadata.ClrType.Name).Distinct().ToArray();
        var campaigns = new HashSet<Guid>();
        var enrollments = new HashSet<Guid>();
        foreach (var entry in entries)
        {
            if (entry.Entity is IWorkspaceOwned owned)
                owners.Add(owned.OwnerId);
            switch (entry.Entity)
            {
                case Enrollment e:
                    campaigns.Add(e.CampaignId);

                    break;
                case AuditEvent a:
                    campaigns.Add(a.CampaignId);

                    break;
                case CandidateSearchBatch b:
                    campaigns.Add(b.CampaignId);

                    break;
                case Message m:
                    enrollments.Add(m.EnrollmentId);

                    break;
                case Interview i:
                    enrollments.Add(i.EnrollmentId);

                    break;
                case LinkedInConversation c:
                    enrollments.Add(c.EnrollmentId);

                    break;
            }
        }

        if (enrollments.Count > 0)
            foreach (var id in await db.Enrollments.IgnoreQueryFilters().Where(x => enrollments.Contains(x.Id)).Select(x => x.CampaignId).ToListAsync(ct))
                campaigns.Add(id);
        foreach (var c in db.Campaigns.Local.Where(x => campaigns.Contains(x.Id)))
        {
            owners.Add(c.OwnerId);
            campaigns.Remove(c.Id);
        }

        if (campaigns.Count > 0)
            foreach (var id in await db.Campaigns.IgnoreQueryFilters().Where(x => campaigns.Contains(x.Id)).Select(x => x.OwnerId).ToListAsync(ct))
                owners.Add(id);

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken ct = default)
    {
        var recipients = owners.ToArray();
        var entities = changed;
        owners = [];
        changed = [];
        if (entities.Length > 0 && recipients.Length > 0)
            await events.ChangedAsync(entities, recipients);

        return result;
    }
}