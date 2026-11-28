using Microsoft.AspNetCore.Mvc;

namespace TalentScout.Api.Features.Connections;

[ApiController]
[Route("api/connections")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ConnectionsController(ConnectionService connections) : ControllerBase
{
    [HttpGet]
    public Task<ConnectionsResponse> List(CancellationToken ct)
    {
        return connections.ListAsync(ct);
    }

    [HttpPost("{provider}/connect")]
    public Task<ConnectionStart> Connect(string provider, ConnectRequest request, CancellationToken ct)
    {
        return connections.ConnectAsync(provider, request, ct);
    }

    [HttpPost("callback/unipile")]
    public async Task<IActionResult> UnipileCallback([FromQuery] string ticket, HostedAuthNotification notification, CancellationToken ct)
    {
        await connections.CompleteLinkedInAsync(ticket, notification, ct);

        return Ok();
    }

    [HttpGet("callback/calendly")]
    public async Task<IActionResult> CalendlyCallback([FromQuery] string state, [FromQuery] string? code, [FromQuery] string? error, CancellationToken ct)
    {
        return Render(await connections.CompleteCalendlyAsync(state, code, error, ct));
    }

    [HttpPost("{id:guid}/disconnect")]
    public async Task<IActionResult> Disconnect(Guid id, CancellationToken ct)
    {
        await connections.DisconnectAsync(id, ct);

        return NoContent();
    }

    [HttpGet("complete")]
    public async Task<IActionResult> Complete([FromQuery] bool failed = false, [FromQuery] string? ticket = null, CancellationToken ct = default)
    {
        return Render(await connections.CompletionAsync(failed, ticket, ct));
    }

    private IActionResult Render(ConnectionCompletion result)
    {
        if (result.Pending)
            Response.Headers["Refresh"] = "2";

        return result.RedirectUrl is { } url ? Redirect(url) : Content(result.Text ?? "", "text/plain");
    }
}