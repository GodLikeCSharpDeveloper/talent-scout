using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TalentScout.Api.Integrations.Scheduling.Calendly;

namespace TalentScout.Api.Features.Interviews;

[AllowAnonymous]
[ApiController]
[Route("api/webhooks/calendly")]
public sealed class CalendlyWebhooksController(CalendlySignature signature, CalendlyWebhookReceiver receiver) : ControllerBase
{
    [HttpPost]
    [Consumes("application/json")]
    [RequestSizeLimit(524288)]
    public async Task<IActionResult> Receive()
    {
        var ct = HttpContext.RequestAborted;
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        var body = buffer.ToArray();

        if (!signature.IsValid(body, Request.Headers["Calendly-Webhook-Signature"].ToString()))
            return Unauthorized();

        CalendlyWebhook? webhook;
        try
        {
            webhook = JsonSerializer.Deserialize<CalendlyWebhook>(body, CalendlyApi.Json);
        }
        catch (JsonException)
        {
            return BadRequest("Invalid Calendly JSON payload.");
        }

        if (webhook is null)
            return BadRequest("Empty Calendly payload.");

        return Ok(await receiver.ReceiveAsync(webhook, ct));
    }
}