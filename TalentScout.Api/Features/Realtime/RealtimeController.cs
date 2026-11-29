using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TalentScout.Api.Infrastructure.Security;

namespace TalentScout.Api.Features.Realtime;

[Authorize(Policy = AuthorizationPolicies.Session)]
[ApiController]
[Route("api/realtime")]
public sealed class RealtimeController(RealtimeTickets tickets) : ControllerBase
{
    [HttpPost("ticket")]
    public object IssueTicket()
    {
        Response.Headers.CacheControl = "no-store";

        return new { ticket = tickets.Issue(), expiresInSeconds = 60 };
    }
}