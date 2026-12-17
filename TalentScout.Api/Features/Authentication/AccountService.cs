using System.Security.Claims;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Authentication;

public sealed class AccountService(
    IIdentityRepository identities,
    SessionService sessions,
    SessionConnections connections,
    ICurrentUser currentUser)
{
    private const int MaxNameLength = 200;

    public async Task<ApplicationUser> SignInAsync(ClaimsPrincipal identity, CancellationToken ct)
    {
        var subject = identity.FindFirstValue("sub")!;
        await identities.LockSubjectAsync(subject, ct);
        var user = await identities.FindUserBySubjectAsync(subject, ct);
        if (user is null)
        {
            user = new ApplicationUser { LinkedInSubject = subject };
            identities.AddUser(user);
        }

        var name = identity.FindFirstValue("name") ?? "LinkedIn user";
        user.Name = name.Length > MaxNameLength ? name[..MaxNameLength] : name;
        var emailVerified = string.Equals(identity.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        user.Email = emailVerified ? identity.FindFirstValue("email") : null;

        return user;
    }

    public Task<AccountResponse> GetCurrentAsync(CancellationToken ct)
    {
        return GetAsync(currentUser.Id, ct);
    }

    public async Task<AccountResponse> GetAsync(Guid userId, CancellationToken ct)
    {
        var user = await identities.FindUserAsync(userId, ct)
                   ?? throw new ApiException(401, "Sign in to TalentScout.");
        var connected = await sessions.HasLinkedInConnectionAsync(user.Id, ct);

        return new AccountResponse(user.Id, user.Name, user.Email, connected, !connected, user.IsAdmin);
    }

    public async Task SignOutAsync(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.SessionId is not { } sessionId)
            return;

        await sessions.RevokeAsync(sessionId, currentUser.Id, ct);
        connections.Revoke(sessionId);
    }
}