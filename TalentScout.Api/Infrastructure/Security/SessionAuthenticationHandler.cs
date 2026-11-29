using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Features.Realtime;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Infrastructure.Security;

public sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionService sessions,
    RealtimeTickets tickets,
    IOptions<SecurityOptions> security)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "TalentScoutSession";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Path.StartsWithSegments("/hubs/workspace"))
        {
            var identity = tickets.Read(Request.Query["access_token"].ToString());

            if (identity is null)
                return AuthenticateResult.Fail("Invalid realtime ticket.");

            var active = identity.SessionId is { } id
                ? await sessions.IsActiveAsync(id, identity.UserId, Context.RequestAborted)
                : security.Value.AllowLegacyApiKey && identity.UserId == DatabaseDefaults.LegacyOwner;

            return active ? Success(identity.UserId, identity.SessionId) : AuthenticateResult.Fail("Session expired.");
        }

        var header = Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var session = await sessions.FindAsync(header[7..], Context.RequestAborted);

            return session is null ? AuthenticateResult.Fail("Session expired.") : Success(session.UserId, session.Id);
        }

        if (security.Value.AllowLegacyApiKey && security.Value.ApiKey.Length >= 32 && Secrets.Matches(Request.Headers["X-Api-Key"].ToString(), security.Value.ApiKey))
            return Success(DatabaseDefaults.LegacyOwner, null);

        return AuthenticateResult.NoResult();
    }

    private AuthenticateResult Success(Guid userId, Guid? sessionId)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        if (sessionId is { } id)
            claims.Add(new Claim("session_id", id.ToString()));

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        return Results.Problem(statusCode: 401, title: "Sign in to TalentScout.").ExecuteAsync(Context);
    }
}