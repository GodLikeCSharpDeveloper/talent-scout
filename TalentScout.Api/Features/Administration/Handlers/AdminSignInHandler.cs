using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Administration.Handlers;

public sealed class AdminSignInHandler(
    IOptions<AdministrationOptions> options,
    IIdentityRepository identities,
    SessionService sessions,
    IUnitOfWork unitOfWork)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);
    private const int MaxInputLength = 256;
    private const string Rejected = "Invalid login or password.";

    public async Task<Result<SignInSession>> HandleAsync(AdminSignInRequest request, CancellationToken ct)
    {
        var configuration = options.Value;
        var login = request.Login?.Trim() ?? "";
        var password = request.Password ?? "";
        if (login.Length > MaxInputLength || password.Length > MaxInputLength)
            return Result<SignInSession>.Unauthorized(Rejected);

        var hash = configuration.Enabled ? configuration.ResolvePasswordHash() : "";
        var passwordMatches = AdminPasswordHasher.Verify(password, hash);
        var loginMatches = Secrets.Matches(login, configuration.Login.Trim());
        if (!configuration.Enabled || !loginMatches || !passwordMatches)
            return Result<SignInSession>.Unauthorized(Rejected);

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await identities.LockSubjectAsync(configuration.Subject, ct);
        var user = await identities.FindUserBySubjectAsync(configuration.Subject, ct);
        if (user is null)
        {
            user = new ApplicationUser { LinkedInSubject = configuration.Subject, Name = configuration.Login.Trim() };
            identities.AddUser(user);
        }

        user.IsAdmin = true;
        user.DisabledAt = null;
        var (token, session) = await sessions.CreateAsync(user.Id, ct, Lifetime);
        await transaction.CommitAsync(ct);

        return Result<SignInSession>.Success(new SignInSession(token, session.ExpiresAt, new SignedInUser(user.Id, user.Name, null), false, false));
    }
}