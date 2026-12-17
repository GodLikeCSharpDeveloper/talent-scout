using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;
using TalentScout.Api.Features.Authentication;

namespace TalentScout.Api.Features.Administration.Handlers;

public sealed class SetUserAccessHandler(
    ICurrentUser currentUser,
    IAdministrationRepository administration,
    IUnitOfWork unitOfWork,
    SessionConnections sessions)
{
    private const int MaxReasonLength = 500;

    public async Task<Result> HandleAsync(Guid id, SetUserAccessRequest request, CancellationToken ct)
    {
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (reason?.Length > MaxReasonLength)
            return Result.Invalid(new ValidationError(nameof(request.Reason), $"Reason must not exceed {MaxReasonLength} characters."));
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var user = await administration.FindUserAsync(id, ct);
        if (user is null)
            return Result.NotFound("User was not found.");
        if ((user.DisabledAt is null) == request.Enabled)
            return Result.Success();

        var now = DateTimeOffset.UtcNow;
        List<Guid> revoked = [];
        if (request.Enabled)
        {
            user.DisabledAt = null;
            user.DisabledReason = null;
        }
        else
        {
            user.DisabledAt = now;
            user.DisabledReason = reason;
            revoked = await administration.RevokeSessionsAsync(id, now, ct);
        }

        administration.Add(
            new AdminAction
            {
                ActorId = currentUser.Id, TargetUserId = id,
                Action = request.Enabled ? AdminActions.UserEnabled : AdminActions.UserDisabled, Details = reason ?? ""
            });
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        foreach (var session in revoked)
            sessions.Revoke(session);

        return Result.Success();
    }
}