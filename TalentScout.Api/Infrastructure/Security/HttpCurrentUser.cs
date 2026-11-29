using System.Security.Claims;
using TalentScout.Api.Application.Abstractions;

namespace TalentScout.Api.Infrastructure.Security;

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true &&
                                   Guid.TryParse(Principal.FindFirstValue(ClaimTypes.NameIdentifier), out _);

    public Guid Id => IsAuthenticated && Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id
        : throw new UnauthorizedAccessException("Sign in to TalentScout.");

    public Guid? SessionId => Guid.TryParse(Principal?.FindFirstValue("session_id"), out var id) ? id : null;
}