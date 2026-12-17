using Ardalis.Result;
using Ardalis.Result.AspNetCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Features.Administration.Handlers;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Api.Shared.Requests;
using TalentScout.Data.ReadModels;

namespace TalentScout.Api.Features.Administration;

[Authorize(Policy = AuthorizationPolicies.Admin)]
[ApiController]
[TranslateResultToActionResult]
[Route("api/admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdministrationController(
    GetAdminUsersHandler getUsers,
    GetAdminUserHandler getUser,
    GetAdminActionsHandler getActions,
    SetUserAccessHandler setAccess,
    AdminSignInHandler signIn,
    DisconnectUserConnectionHandler disconnect) : ControllerBase
{
    [HttpGet("users")]
    public Task<Result<List<AdminUserRecord>>> GetUsers(CancellationToken ct)
    {
        return getUsers.HandleAsync(ct);
    }

    [HttpGet("users/{id:guid}")]
    public Task<Result<AdminUserDetail>> GetUser(Guid id, CancellationToken ct)
    {
        return getUser.HandleAsync(id, ct);
    }

    [HttpPut("users/{id:guid}/access")]
    public Task<Result> SetAccess(Guid id, SetUserAccessRequest request, CancellationToken ct)
    {
        return setAccess.HandleAsync(id, request, ct);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting(AuthorizationPolicies.AdminSignInRateLimit)]
    public Task<Result<SignInSession>> SignIn(AdminSignInRequest request, CancellationToken ct)
    {
        return signIn.HandleAsync(request, ct);
    }

    [HttpPost("connections/{id:guid}/disconnect")]
    public Task<Result> Disconnect(Guid id, CancellationToken ct)
    {
        return disconnect.HandleAsync(id, ct);
    }

    [HttpGet("actions")]
    public Task<Result<List<AdminActionRecord>>> GetActions([FromQuery] PaginationRequest request, CancellationToken ct)
    {
        return getActions.HandleAsync(request, ct);
    }
}