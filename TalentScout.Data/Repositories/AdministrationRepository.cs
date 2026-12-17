using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using TalentScout.Data.ReadModels;

namespace TalentScout.Data.Repositories;

public sealed class AdministrationRepository(AppDbContext db) : IAdministrationRepository
{
    public async Task<List<AdminUserRecord>> GetUsersAsync(DateTimeOffset now, CancellationToken ct)
    {
        var users = await Summaries(db.Users, now).ToListAsync(ct);

        return users.OrderByDescending(x => x.LastSignInAt ?? x.CreatedAt).ThenBy(x => x.Id).ToList();
    }

    public Task<AdminUserRecord?> GetUserSummaryAsync(Guid id, DateTimeOffset now, CancellationToken ct)
    {
        return Summaries(db.Users.Where(x => x.Id == id), now).SingleOrDefaultAsync(ct);
    }

    public Task<List<AdminCampaignRecord>> GetCampaignsAsync(Guid ownerId, CancellationToken ct)
    {
        return db.Campaigns.AsNoTracking().Where(x => x.OwnerId == ownerId).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new AdminCampaignRecord(
                x.Id,
                x.Name,
                x.JobTitle,
                x.Status,
                x.CreatedAt,
                db.Enrollments.Count(e => e.CampaignId == x.Id),
                db.Messages.Count(m => m.SentAt != null && m.Kind != MessageKind.Reply && db.Enrollments.Any(e => e.Id == m.EnrollmentId && e.CampaignId == x.Id)),
                db.Interviews.Count(i => db.Enrollments.Any(e => e.Id == i.EnrollmentId && e.CampaignId == x.Id))))
            .ToListAsync(ct);
    }

    public Task<List<AdminActivityRecord>> GetActivityAsync(Guid ownerId, int take, CancellationToken ct)
    {
        return db.AuditEvents.AsNoTracking()
            .Join(db.Campaigns.Where(c => c.OwnerId == ownerId), a => a.CampaignId, c => c.Id, (a, c) => new { Event = a, Campaign = c.Name })
            .OrderByDescending(x => x.Event.OccurredAt).ThenBy(x => x.Event.Id).Take(take)
            .Select(x => new AdminActivityRecord(x.Event.CampaignId, x.Campaign, x.Event.EnrollmentId, x.Event.Action, x.Event.Details, x.Event.OccurredAt))
            .ToListAsync(ct);
    }

    public Task<List<AdminActionRecord>> GetActionsAsync(Guid? targetUserId, int skip, int take, CancellationToken ct)
    {
        return db.AdminActions.AsNoTracking().Where(x => targetUserId == null || x.TargetUserId == targetUserId)
            .OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id).Skip(skip).Take(take)
            .Select(x => new AdminActionRecord(
                x.Id,
                x.ActorId,
                db.Users.Where(u => u.Id == x.ActorId).Select(u => u.Name).Single(),
                x.TargetUserId,
                db.Users.Where(u => u.Id == x.TargetUserId).Select(u => u.Name).Single(),
                x.Action,
                x.Details,
                x.OccurredAt))
            .ToListAsync(ct);
    }

    public Task<ApplicationUser?> FindUserAsync(Guid id, CancellationToken ct)
    {
        return db.Users.SingleOrDefaultAsync(x => x.Id == id && x.Id != DatabaseDefaults.LegacyOwner && !x.IsAdmin, ct);
    }

    public async Task<List<Guid>> RevokeSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var active = db.Sessions.Where(x => x.UserId == userId && x.RevokedAt == null && x.ExpiresAt > now);
        var ids = await active.Select(x => x.Id).ToListAsync(ct);
        await active.ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);

        return ids;
    }

    public void Add(AdminAction action)
    {
        db.AdminActions.Add(action);
    }

    private IQueryable<AdminUserRecord> Summaries(IQueryable<ApplicationUser> users, DateTimeOffset now)
    {
        var week = now.AddDays(-7);

        return users.AsNoTracking().Where(x => x.Id != DatabaseDefaults.LegacyOwner && !x.IsAdmin).Select(x => new AdminUserRecord(
            x.Id,
            x.Name,
            x.Email,
            x.IsAdmin,
            x.DisabledAt,
            x.DisabledReason,
            x.CreatedAt,
            db.Sessions.Where(s => s.UserId == x.Id).Max(s => (DateTimeOffset?)s.CreatedAt),
            db.Sessions.Count(s => s.UserId == x.Id && s.RevokedAt == null && s.ExpiresAt > now),
            db.Campaigns.Count(c => c.OwnerId == x.Id),
            db.Campaigns.Count(c => c.OwnerId == x.Id && c.Status == CampaignStatus.Active),
            db.Candidates.Count(c => c.OwnerId == x.Id),
            db.Messages.Count(m => m.SentAt >= week && m.Kind != MessageKind.Reply && db.Enrollments.Any(e => e.Id == m.EnrollmentId && e.Campaign.OwnerId == x.Id)),
            db.IntegrationConnections.Where(c => c.OwnerId == x.Id && c.Provider == IntegrationProvider.LinkedIn && c.Status != IntegrationStatus.Disconnected)
                .OrderBy(c => c.CreatedAt).Select(c => (IntegrationStatus?)c.Status).FirstOrDefault(),
            db.IntegrationConnections.Where(c => c.OwnerId == x.Id && c.Provider == IntegrationProvider.Calendly && c.Status != IntegrationStatus.Disconnected)
                .OrderBy(c => c.CreatedAt).Select(c => (IntegrationStatus?)c.Status).FirstOrDefault()));
    }
}