using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Infrastructure.Security;
public sealed class AuthenticationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IOptions<LinkedInOptions> linkedIn, WorkspaceScope workspace, SessionService sessions)
    {
        workspace.Public();
        var access = RouteAccess.Classify(context.Request);
        if (access == Access.Anonymous) { await next(context); return; }
        if (access == Access.UnipileWebhook)
        {
            var supplied = context.Request.Headers["X-Unipile-Secret"].ToString();
            if (!linkedIn.Value.IsConfigured || linkedIn.Value.WebhookSecret.Length < 32 || !Secrets.Matches(supplied, linkedIn.Value.WebhookSecret))
            {
                await Results.Problem(statusCode: 401, title: "A valid webhook secret is required.").ExecuteAsync(context);
                return;
            }
        }
        if (access is Access.ProviderCallback or Access.UnipileWebhook) { workspace.System(); await next(context); return; }
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await context.ChallengeAsync(SessionAuthenticationHandler.SchemeName);
            return;
        }
        var sessionId = Guid.TryParse(context.User.FindFirstValue("session_id"), out var id) ? id : (Guid?)null;
        workspace.ForUser(userId, sessionId);
        if (sessionId is not null && access != Access.RealtimeHub && !LinkedInOnboarding.IsAllowedBeforeConnection(context.Request) &&
            !await sessions.HasLinkedInConnectionAsync(userId, context.RequestAborted))
        {
            await Results.Problem(statusCode: 403, title: "Connect LinkedIn to continue.",
                detail: "Connect your LinkedIn account through Unipile to finish sign-in.",
                extensions: new Dictionary<string, object?> { ["code"] = LinkedInOnboarding.RequiredCode }).ExecuteAsync(context);
            return;
        }
        await next(context);
    }
}
