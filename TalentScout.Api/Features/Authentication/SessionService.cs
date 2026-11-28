using TalentScout.Data.Repositories;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Features.Authentication;

public sealed record SignedInUser(Guid Id, string Name, string? Email);

public sealed class SessionService(IIdentityRepository identities, IUnitOfWork unitOfWork)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan ExpiredRetention = TimeSpan.FromDays(1);

    public Task<ApplicationSession?> FindAsync(string token, CancellationToken ct)
    {
        if (token.Length is < 32 or > 128)
            return Task.FromResult<ApplicationSession?>(null);

        var hash = Secrets.Hash(token);

        return identities.FindSessionAsync(hash, ct);
    }

    public Task<bool> IsActiveAsync(Guid id, Guid userId, CancellationToken ct)
    {
        return identities.IsSessionActiveAsync(id, userId, ct);
    }
    public Task<bool> HasLinkedInConnectionAsync(Guid userId, CancellationToken ct)
    {
        return identities.HasLinkedInConnectionAsync(userId, ct);
    }

    public async Task<(string Token, ApplicationSession Session)> CreateAsync(Guid userId, CancellationToken ct)
    {
        var token = Secrets.NewToken();
        var session = new ApplicationSession { UserId = userId, TokenHash = Secrets.Hash(token), ExpiresAt = DateTimeOffset.UtcNow.Add(Lifetime) };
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