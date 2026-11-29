using Microsoft.AspNetCore.Authorization;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Authentication;

namespace TalentScout.Api.Infrastructure.Security;

public static class AuthorizationPolicies
{
    public const string Session = "Session";
    public const string ConnectAccount = "ConnectAccount";
    public const string UnipileWebhook = "UnipileWebhook";
    public const string LinkedInRequiredCode = "linkedin_connection_required";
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