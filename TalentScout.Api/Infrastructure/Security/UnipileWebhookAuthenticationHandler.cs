using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using TalentScout.Api.Integrations.LinkedIn.Options;

namespace TalentScout.Api.Infrastructure.Security;

public sealed class UnipileWebhookAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<UnipileLinkedInOptions> unipile)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "UnipileWebhook";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var supplied = Request.Headers["X-Unipile-Secret"].ToString();

        if (!unipile.Value.IsConfigured || unipile.Value.WebhookSecret.Length < 32 || !Secrets.Matches(supplied, unipile.Value.WebhookSecret))
            return Task.FromResult(AuthenticateResult.Fail("A valid webhook secret is required."));

        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Unipile")], SchemeName));

        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        return Results.Problem(statusCode: 401, title: "A valid webhook secret is required.").ExecuteAsync(Context);
    }
}