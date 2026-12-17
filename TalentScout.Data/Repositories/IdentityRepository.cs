using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Repositories;

public sealed class IdentityRepository(AppDbContext db) : IIdentityRepository
{
    public Task<ApplicationSession?> FindSessionAsync(string hash, CancellationToken ct)
    {
        return Enabled().SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
    }

    public Task<ApplicationSession?> FindSessionAsync(Guid id, Guid userId, CancellationToken ct)
    {
        return Enabled().SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
    }

    public Task<List<Guid>> GetActiveSessionIdsAsync(Guid userId, CancellationToken ct = default)
    {
        return db.Sessions.Where(x => x.UserId == userId && x.RevokedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow).Select(x => x.Id).ToListAsync(ct);
    }

    public Task<bool> HasLinkedInConnectionAsync(Guid userId, CancellationToken ct)
    {
        return db.IntegrationConnections.AnyAsync(x => x.OwnerId == userId && x.Provider == IntegrationProvider.LinkedIn && x.Status != IntegrationStatus.Disconnected, ct);
    }

    public void AddSession(ApplicationSession session)
    {
        db.Sessions.Add(session);
    }

    public Task DeleteExpiredSessionsAsync(DateTimeOffset before, CancellationToken ct)
    {
        return db.Sessions.Where(x => x.ExpiresAt < before).ExecuteDeleteAsync(ct);
    }

    public Task RevokeSessionAsync(Guid id, Guid userId, CancellationToken ct)
    {
        return db.Sessions.Where(x => x.Id == id && x.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), ct);
    }

    public Task LockSubjectAsync(string subject, CancellationToken ct)
    {
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"linkedin-login:" + subject}, 0))", ct);
    }

    public Task<ApplicationUser?> FindUserBySubjectAsync(string subject, CancellationToken ct)
    {
        return db.Users.SingleOrDefaultAsync(x => x.LinkedInSubject == subject, ct);
    }

    public Task<ApplicationUser?> FindUserAsync(Guid id, CancellationToken ct)
    {
        return db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public void AddUser(ApplicationUser user)
    {
        db.Users.Add(user);
    }

    public void AddSignInAttempt(SignInAttempt attempt)
    {
        db.SignInAttempts.Add(attempt);
    }

    public Task DeleteSignInAttemptAsync(string stateHash, CancellationToken ct)
    {
        return db.SignInAttempts.Where(x => x.StateHash == stateHash).ExecuteDeleteAsync(ct);
    }

    public Task DeleteExpiredSignInAttemptsAsync(DateTimeOffset before, CancellationToken ct)
    {
        return db.SignInAttempts.Where(x => x.ExpiresAt < before).ExecuteDeleteAsync(ct);
    }

    public Task<SignInAttempt?> FindSignInAttemptAsync(string hash, CancellationToken ct)
    {
        return db.SignInAttempts.SingleOrDefaultAsync(x => x.StateHash == hash && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
    }

    public async Task<bool> ClaimCallbackAsync(string hash, CancellationToken ct)
    {
        return await db.SignInAttempts.Where(x => x.StateHash == hash && x.CallbackUsedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.CallbackUsedAt, DateTimeOffset.UtcNow), ct) == 1;
    }

    public Task<SignInAttempt?> FindExchangeAsync(string codeHash, string challenge, DateTimeOffset after, CancellationToken ct)
    {
        return db.SignInAttempts.SingleOrDefaultAsync(x => x.CompletionCodeHash == codeHash && x.ProofChallenge == challenge && x.UserId != null && x.CompletedAt > after && x.ExchangedAt == null, ct);
    }

    public async Task<bool> ClaimExchangeAsync(string hash, CancellationToken ct)
    {
        return await db.SignInAttempts.Where(x => x.StateHash == hash && x.ExchangedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.ExchangedAt, DateTimeOffset.UtcNow), ct) == 1;
    }

    private IQueryable<ApplicationSession> Enabled()
    {
        return db.Sessions.AsNoTracking().Where(x => db.Users.Any(u => u.Id == x.UserId && u.DisabledAt == null));
    }
}