using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface IIdentityRepository
{
    Task<ApplicationSession?> FindSessionAsync(string hash, CancellationToken ct);
    Task<ApplicationSession?> FindSessionAsync(Guid id, Guid userId, CancellationToken ct);
    Task<List<Guid>> GetActiveSessionIdsAsync(Guid userId, CancellationToken ct = default);
    Task<bool> HasLinkedInConnectionAsync(Guid userId, CancellationToken ct);
    void AddSession(ApplicationSession session);
    Task DeleteExpiredSessionsAsync(DateTimeOffset before, CancellationToken ct);
    Task RevokeSessionAsync(Guid id, Guid userId, CancellationToken ct);
    Task LockSubjectAsync(string subject, CancellationToken ct);
    Task<ApplicationUser?> FindUserBySubjectAsync(string subject, CancellationToken ct);
    Task<ApplicationUser?> FindUserAsync(Guid id, CancellationToken ct);
    void AddUser(ApplicationUser user);
    void AddSignInAttempt(SignInAttempt attempt);
    Task DeleteSignInAttemptAsync(string stateHash, CancellationToken ct);
    Task DeleteExpiredSignInAttemptsAsync(DateTimeOffset before, CancellationToken ct);
    Task<SignInAttempt?> FindSignInAttemptAsync(string hash, CancellationToken ct);
    Task<bool> ClaimCallbackAsync(string hash, CancellationToken ct);
    Task<SignInAttempt?> FindExchangeAsync(string codeHash, string challenge, DateTimeOffset after, CancellationToken ct);
    Task<bool> ClaimExchangeAsync(string hash, CancellationToken ct);
}