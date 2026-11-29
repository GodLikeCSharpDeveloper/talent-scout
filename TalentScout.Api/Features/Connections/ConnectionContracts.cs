using System.Text.Json.Serialization;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Features.Connections;

public sealed record ConnectRequest(Guid? ReconnectId = null, string? ReturnUrl = null);

public sealed record HostedAuthNotification(
    string Status,
    [property: JsonPropertyName("account_id")]
    string AccountId,
    string Name);

public sealed record ConnectionStart(string Url, string FlowState);

public sealed record ConnectionCompletion(string? RedirectUrl = null, string? Text = null, bool Pending = false);

public sealed record ConnectionsResponse(bool LinkedInAvailable, bool CalendlyAvailable, IReadOnlyList<ConnectionView> Connections);

public sealed record ConnectionView(
    Guid Id,
    IntegrationProvider Provider,
    string ExternalId,
    string Name,
    IntegrationStatus Status,
    string? LastError,
    string? SchedulingUrl,
    DateTimeOffset CreatedAt,
    LinkedInAccountRestriction? Restriction);