using Ardalis.Result;
using Ardalis.Result.AspNetCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TalentScout.Api.Features.LinkedIn.Handlers;
using TalentScout.Api.Features.LinkedIn.Requests;
using TalentScout.Api.Features.LinkedIn.Responses;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Shared.Requests;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Features.LinkedIn;

[Authorize]
[ApiController]
[TranslateResultToActionResult]
[Route("api/integrations/linkedin")]
public sealed class LinkedInIntegrationController(
    GetLinkedInIntegrationStatusHandler getStatus,
    GetLinkedInAccountsHandler getAccounts,
    ImportLinkedInProfileHandler importProfile,
    GetUnipileWebhookEventsHandler getEvents,
    GetLinkedInLocationsHandler getLocations) : ControllerBase
{
    [HttpGet]
    public Task<Result<LinkedInIntegrationStatusResponse>> GetStatus(CancellationToken ct)
    {
        return getStatus.HandleAsync(ct);
    }

    [HttpGet("accounts")]
    public Task<Result<IReadOnlyList<LinkedInAccount>>> GetAccounts(CancellationToken ct)
    {
        return getAccounts.HandleAsync(ct);
    }

    [HttpGet("locations")]
    public Task<Result<List<LinkedInSearchLocation>>> Locations([FromQuery] string query, [FromQuery] Guid? connectionId, CancellationToken ct)
    {
        return getLocations.HandleAsync(query, connectionId, ct);
    }

    [HttpPost("profiles/import")]
    public Task<Result<Candidate>> ImportProfile(ImportLinkedInProfileRequest request, CancellationToken ct)
    {
        return importProfile.HandleAsync(request, ct);
    }

    [HttpGet("webhook-events")]
    public Task<Result<List<LinkedInWebhookEvent>>> GetWebhookEvents([FromQuery] PaginationRequest request, CancellationToken ct)
    {
        return getEvents.HandleAsync(request, ct);
    }
}