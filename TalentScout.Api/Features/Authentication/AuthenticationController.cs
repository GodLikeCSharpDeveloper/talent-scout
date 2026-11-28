using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace TalentScout.Api.Features.Authentication;

[ApiController, Route("api/auth"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthenticationController(LinkedInSignInService signIn, AccountService accounts) : ControllerBase
{
    [HttpPost("linkedin/start"), EnableRateLimiting("sign-in")]
    public Task<SignInStart> Start(SignInRequest request, CancellationToken ct) => signIn.StartAsync(request, ct);

    [HttpGet("callback/linkedin"), EnableRateLimiting("sign-in")]
    public async Task<IActionResult> Callback([FromQuery] string state, [FromQuery] string? code, [FromQuery] string? error, CancellationToken ct)
        => Redirect(await signIn.CompleteAsync(state, code, error, ct));

    [HttpPost("session/exchange"), EnableRateLimiting("sign-in")]
    public Task<SignInSession> Exchange(ExchangeSignInRequest request, CancellationToken ct) => signIn.ExchangeAsync(request, ct);

    [HttpGet("me")]
    public Task<AccountResponse> Me(CancellationToken ct) => accounts.GetCurrentAsync(ct);

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await accounts.SignOutAsync(ct);
        return NoContent();
    }
}
