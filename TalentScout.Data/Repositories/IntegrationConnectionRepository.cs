using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using TalentScout.Data.ReadModels;

namespace TalentScout.Data.Repositories;

public sealed class IntegrationConnectionRepository(AppDbContext db) : IIntegrationConnectionRepository
{
    public Task<List<IntegrationConnectionRecord>> ListAsync(CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AsNoTracking().OrderBy(x => x.Provider).ThenBy(x => x.Name).Select(x => new IntegrationConnectionRecord(x, db.LinkedInAccountRestrictions.FirstOrDefault(r => x.Provider == IntegrationProvider.LinkedIn && r.AccountId == x.ExternalId))).ToListAsync(ct);
    }

    public Task<List<IntegrationConnection>> GetConnectedAsync(IntegrationProvider provider, Guid? id, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AsNoTracking().Where(x => x.Provider == provider && x.Status == IntegrationStatus.Connected && (id == null || x.Id == id)).Take(2).ToListAsync(ct);
    }

    public Task<bool> HasActiveAsync(IntegrationProvider provider, Guid? exceptId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AnyAsync(
            x => x.Provider == provider && x.Status != IntegrationStatus.Disconnected &&
                 (exceptId == null || x.Id != exceptId),
            ct);
    }

    public Task<IntegrationConnection?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<IntegrationConnection?> FindByExternalIdAsync(IntegrationProvider provider, string externalId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).SingleOrDefaultAsync(x => x.Provider == provider && x.ExternalId == externalId, ct);
    }

    public Task<bool> BelongsToAnotherOwnerAsync(IntegrationProvider provider, string externalId, Guid ownerId, CancellationToken ct)
    {
        return db.IntegrationConnections.AnyAsync(x => x.Provider == provider && x.ExternalId == externalId && x.OwnerId != ownerId, ct);
    }

    public Task<Guid[]> GetOwnerIdsAsync(IntegrationProvider provider, string externalId, CancellationToken ct)
    {
        return db.IntegrationConnections.Where(x => x.Provider == provider && x.ExternalId == externalId).Select(x => x.OwnerId).ToArrayAsync(ct);
    }

    public void Add(IntegrationConnection connection)
    {
        db.IntegrationConnections.Add(connection);
    }

    public Task LockAsync(Guid id, CancellationToken ct)
    {
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 0))", ct);
    }

    public Task UpdateLinkedInStatusAsync(string accountId, IntegrationStatus status, CancellationToken ct)
    {
        return db.IntegrationConnections.Where(x => x.Provider == IntegrationProvider.LinkedIn && x.ExternalId == accountId && x.Status != IntegrationStatus.Disconnected).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status), ct);
    }

    public Task<bool> HasOtherSenderAsync(Guid campaignId, string externalId, CancellationToken ct, Guid? ownerId = null)
    {
        return db.LinkedInConversations.AnyAsync(x => x.AccountId != externalId && db.Enrollments.Any(e => e.Id == x.EnrollmentId && e.CampaignId == campaignId), ct);
    }

    public Task<bool> HasBookingLinksAsync(Guid campaignId, CancellationToken ct, Guid? ownerId = null)
    {
        return db.Enrollments.AnyAsync(x => x.CampaignId == campaignId && x.InterviewBookingToken != null, ct);
    }

    public Task DeleteExpiredLoginsAsync(DateTimeOffset before, CancellationToken ct)
    {
        return db.IntegrationLogins.Where(x => x.ExpiresAt < before).ExecuteDeleteAsync(ct);
    }

    public void AddLogin(IntegrationLogin login)
    {
        db.IntegrationLogins.Add(login);
    }

    public Task<IntegrationLogin?> FindLoginAsync(string hash, IntegrationProvider provider, CancellationToken ct)
    {
        return db.IntegrationLogins.SingleOrDefaultAsync(x => x.StateHash == hash && x.Provider == provider && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
    }

    public async Task<bool> ConsumeLoginAsync(string hash, CancellationToken ct)
    {
        return await db.IntegrationLogins.Where(x => x.StateHash == hash && x.ConsumedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAt, DateTimeOffset.UtcNow), ct) == 1;
    }

    public Task RecordLoginFailureAsync(string hash, string reason, CancellationToken ct)
    {
        return db.IntegrationLogins.Where(x => x.StateHash == hash && x.ConsumedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAt, DateTimeOffset.UtcNow).SetProperty(x => x.FailureReason, reason), ct);
    }

    private IQueryable<IntegrationConnection> Query(Guid? ownerId)
    {
        return db.IntegrationConnections.Where(x => ownerId == null || x.OwnerId == ownerId);
    }
}