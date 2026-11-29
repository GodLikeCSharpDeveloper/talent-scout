using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Features.Interviews.Handlers;
using TalentScout.Api.Features.Interviews.Requests;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Integrations.Scheduling.Calendly;

public sealed record CalendlyWebhookReceipt(bool Recorded, string? Reason = null);

public sealed class CalendlyWebhookReceiver(
    ICurrentUser currentUser,
    CalendlyWebhookAdapter adapter,
    IEnrollmentRepository enrollments,
    RecordBookingHandler record,
    CalendlySession session,
    ICalendlyApi api)
{
    public async Task<CalendlyWebhookReceipt> ReceiveAsync(CalendlyWebhook webhook, CancellationToken ct)
    {
        if (webhook.Event != "invitee.created" || !Guid.TryParse(webhook.Payload?.Tracking?.UtmContent, out var token))
            return new CalendlyWebhookReceipt(false, "UnrelatedEvent");

        var enrollment = await enrollments.FindByBookingTokenAsync(token, ct);

        if (enrollment is null)
            return new CalendlyWebhookReceipt(false, "UnknownBookingLink");

        var details = await enrollments.GetDetailsAsync(enrollment.Id, ct, currentUser.IsAuthenticated ? currentUser.Id : null);
        session.ConnectionId = details!.Campaign.CalendlyConnectionId;
        session.OwnerId = details.Campaign.OwnerId;
        var connection = await session.GetConnectionAsync(ct);
        var scheduled = webhook.Payload!.ScheduledEvent ?? await api.GetEventAsync(webhook.Payload.Event!, ct);

        if (scheduled.EventMemberships?.Any(x => x.User == connection.ExternalId) != true)
            return new CalendlyWebhookReceipt(false, "DifferentCalendlyAccount");

        var booking = await adapter.ReadAsync(webhook with { Payload = webhook.Payload with { ScheduledEvent = scheduled } }, ct);

        if (booking is null)
            return new CalendlyWebhookReceipt(false);

        var result = await record.HandleAsync(new RecordBookingRequest(enrollment.Id, "calendly", booking.ExternalId, booking.StartsAt, booking.EndsAt), ct);

        if (!result.IsSuccess)
            throw new ApiException(503, "Calendly booking could not be recorded yet. Delivery can be retried.");

        return new CalendlyWebhookReceipt(true);
    }
}