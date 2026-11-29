using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalentScout.Api.Infrastructure.Security;

namespace TalentScout.Api.Features.Authentication;

[Authorize(Policy = AuthorizationPolicies.Session)]
[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthenticationController(LinkedInSignInService signIn, AccountService accounts) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("linkedin/start")]
    [EnableRateLimiting("sign-in")]
    public Task<SignInStart> Start(SignInRequest request, CancellationToken ct)
    {
        return signIn.StartAsync(request, ct);
    }

    [AllowAnonymous]
    [HttpGet("callback/linkedin")]
    [EnableRateLimiting("sign-in")]
    public async Task<IActionResult> Callback([FromQuery] string state, [FromQuery] string? code, [FromQuery] string? error, CancellationToken ct)
    {
        return Redirect(await signIn.CompleteAsync(state, code, error, ct));
    }

    [AllowAnonymous]
    [HttpPost("session/exchange")]
    [EnableRateLimiting("sign-in")]
    public Task<SignInSession> Exchange(ExchangeSignInRequest request, CancellationToken ct)
    {
        return signIn.ExchangeAsync(request, ct);
    }

    [HttpGet("me")]
    public Task<AccountResponse> Me(CancellationToken ct)
    {
        return accounts.GetCurrentAsync(ct);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await accounts.SignOutAsync(ct);

        return NoContent();
    }
}