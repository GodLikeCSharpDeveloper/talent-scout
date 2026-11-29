using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace TalentScout.Api.Infrastructure.Security;

public sealed class AuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler fallback = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Forbidden && result.AuthorizationFailure?.FailureReasons.Any(reason =>
                reason.Message == AuthorizationPolicies.LinkedInRequiredCode) == true)
        {
            return Results.Problem(
                statusCode: 403,
                title: "Connect LinkedIn to continue.",
                detail: "Connect your LinkedIn account through Unipile to finish sign-in.",
                extensions: new Dictionary<string, object?> { ["code"] = AuthorizationPolicies.LinkedInRequiredCode }).ExecuteAsync(context);
        }

        return fallback.HandleAsync(next, context, policy, result);
    }
}