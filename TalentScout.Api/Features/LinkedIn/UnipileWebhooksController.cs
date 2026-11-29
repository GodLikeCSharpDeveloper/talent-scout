using System.Text.Json;
using Ardalis.Result;
using Ardalis.Result.AspNetCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TalentScout.Api.Features.LinkedIn.Handlers;
using TalentScout.Api.Features.LinkedIn.Requests;
using TalentScout.Api.Features.LinkedIn.Responses;
using TalentScout.Api.Infrastructure.Security;

namespace TalentScout.Api.Features.LinkedIn;

[Authorize(Policy = AuthorizationPolicies.UnipileWebhook)]
[ApiController]
[TranslateResultToActionResult]
[Route("api/webhooks/unipile")]
public sealed class UnipileWebhooksController(ReceiveUnipileWebhookHandler receive) : ControllerBase
{
    [HttpPost]
    [Consumes("application/json", "application/x-www-form-urlencoded")]
    [RequestSizeLimit(524288)]
    public async Task<Result<UnipileWebhookReceipt>> Receive()
    {
        var ct = HttpContext.RequestAborted;
        UnipileWebhookRequest? request;
        try
        {
            request = await JsonSerializer.DeserializeAsync<UnipileWebhookRequest>(Request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return Result<UnipileWebhookReceipt>.Invalid(new ValidationError("Body", "Webhook body must contain valid JSON."));
        }

        return request is null
            ? Result<UnipileWebhookReceipt>.Invalid(new ValidationError("Body", "Webhook body must contain a JSON object."))
            : await receive.HandleAsync(request, ct);
    }
}