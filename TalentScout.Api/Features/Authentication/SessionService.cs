using TalentScout.Api.Infrastructure.Security;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Authentication;

public sealed record SignedInUser(Guid Id, string Name, string? Email);

public sealed class SessionService(IIdentityRepository identities, IUnitOfWork unitOfWork)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan ExpiredRetention = TimeSpan.FromDays(1);

    public async Task<ApplicationSession?> FindAsync(string token, CancellationToken ct)
    {
        if (token.Length is < 32 or > 128)
            return null;

        var hash = Secrets.Hash(token);

        var session = await identities.FindSessionAsync(hash, ct);

        return IsActive(session) ? session : null;
    }

    public async Task<bool> IsActiveAsync(Guid id, Guid userId, CancellationToken ct)
    {
        return IsActive(await identities.FindSessionAsync(id, userId, ct));
    }

    private static bool IsActive(ApplicationSession? session)
    {
        return session is { RevokedAt: null } && session.ExpiresAt > DateTimeOffset.UtcNow;
    }

    public Task<bool> HasLinkedInConnectionAsync(Guid userId, CancellationToken ct)
    {
        return identities.HasLinkedInConnectionAsync(userId, ct);
    }

    public async Task<(string Token, ApplicationSession Session)> CreateAsync(Guid userId, CancellationToken ct, TimeSpan? lifetime = null)
    {
        var token = Secrets.NewToken();
        var session = new ApplicationSession { UserId = userId, TokenHash = Secrets.Hash(token), ExpiresAt = DateTimeOffset.UtcNow.Add(lifetime ?? Lifetime) };
        identities.AddSession(session);
        await identities.DeleteExpiredSessionsAsync(DateTimeOffset.UtcNow - ExpiredRetention, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return (token, session);
    }

    public async Task RevokeAsync(Guid sessionId, Guid userId, CancellationToken ct)
    {
        await identities.RevokeSessionAsync(sessionId, userId, ct);
    }
}