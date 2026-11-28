namespace TalentScout.Api.Integrations.Scheduling.Calendly;

public sealed class CalendlyWebhookAdapter(ICalendlyApi api)
{
    public async Task<InterviewBookingNotification?> ReadAsync(CalendlyWebhook webhook, CancellationToken ct)
    {
        if (webhook.Event != "invitee.created")
            return null;

        var invitee = webhook.Payload;

        if (!Guid.TryParse(invitee?.Tracking?.UtmContent, out var token))
            return null;

        if (string.IsNullOrWhiteSpace(invitee.Uri) || invitee.Uri.Length > 500 || string.IsNullOrWhiteSpace(invitee.Event))
            throw new ApiException(400, "Calendly booking identifiers are missing.");

        var scheduled = invitee.ScheduledEvent ?? await api.GetEventAsync(invitee.Event, ct);

        if (scheduled.StartTime == default || scheduled.EndTime <= scheduled.StartTime)
            throw new ApiException(400, "Calendly booking times are invalid.");

        return new InterviewBookingNotification(token, invitee.Uri, scheduled.StartTime, scheduled.EndTime);
    }
}