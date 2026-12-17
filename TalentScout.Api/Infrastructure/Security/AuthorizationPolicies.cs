using Microsoft.AspNetCore.Authorization;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Administration;
using TalentScout.Api.Features.Authentication;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Infrastructure.Security;

public static class AuthorizationPolicies
{
    public const string Session = "Session";
    public const string ConnectAccount = "ConnectAccount";
    public const string UnipileWebhook = "UnipileWebhook";
    public const string Admin = "Admin";
    public const string AdminSignInRateLimit = "admin-sign-in";
    public const string LinkedInRequiredCode = "linkedin_connection_required";
}

public sealed record AdministratorRequirement : IAuthorizationRequirement;

public sealed class AdministratorAuthorizationHandler(ICurrentUser user, IIdentityRepository identities, IOptions<AdministrationOptions> options)
    : AuthorizationHandler<AdministratorRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdministratorRequirement requirement)
    {
        if (!options.Value.Enabled || !user.IsAuthenticated || user.SessionId is null)
            return;

        var ct = (context.Resource as HttpContext)?.RequestAborted ?? default;
        if (await identities.FindUserAsync(user.Id, ct) is { IsAdmin: true, DisabledAt: null } admin &&
            admin.LinkedInSubject == options.Value.Subject)
            context.Succeed(requirement);
    }
}

public sealed record LinkedInConnectionRequirement(bool AllowLinkedInConnect = false) : IAuthorizationRequirement;

public sealed class LinkedInConnectionAuthorizationHandler(ICurrentUser user, SessionService sessions)
    : AuthorizationHandler<LinkedInConnectionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, LinkedInConnectionRequirement requirement)
    {
        if (!user.IsAuthenticated)
            return;

        var request = (context.Resource as HttpContext)?.Request;
        var connectingLinkedIn = requirement.AllowLinkedInConnect &&
                                 string.Equals(request?.RouteValues["provider"]?.ToString(), "LinkedIn", StringComparison.OrdinalIgnoreCase);
        if (user.SessionId is null || connectingLinkedIn ||
            await sessions.HasLinkedInConnectionAsync(user.Id, request?.HttpContext.RequestAborted ?? default))
            context.Succeed(requirement);
        else
            context.Fail(new AuthorizationFailureReason(this, AuthorizationPolicies.LinkedInRequiredCode));
    }
}