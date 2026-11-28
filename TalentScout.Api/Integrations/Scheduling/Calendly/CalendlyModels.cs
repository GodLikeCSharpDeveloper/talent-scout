namespace TalentScout.Api.Integrations.Scheduling.Calendly;

public sealed record CalendlyResource<T>(T Resource);

public sealed record CalendlyPage<T>(IReadOnlyList<T> Collection, CalendlyPagination? Pagination);

public sealed record CalendlyPagination(string? NextPageToken);

public sealed record CalendlyUser(string Uri, string CurrentOrganization, string? Name = null, string? SchedulingUrl = null);

public sealed record CalendlySubscription(string CallbackUrl, string State, IReadOnlyList<string> Events);

public sealed record CalendlyEventMembership(string User);

public sealed record CalendlyScheduledEvent(string? Uri, DateTimeOffset StartTime, DateTimeOffset EndTime, IReadOnlyList<CalendlyEventMembership>? EventMemberships = null);

public sealed record CalendlyTracking(string? UtmContent);

public sealed record CalendlyInvitee(string? Uri, string? Event, CalendlyTracking? Tracking, CalendlyScheduledEvent? ScheduledEvent);

public sealed record CalendlyWebhook(string? Event, CalendlyInvitee? Payload);

public sealed record InterviewBookingNotification(Guid Token, string ExternalId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);