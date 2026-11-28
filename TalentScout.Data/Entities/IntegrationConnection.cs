using System.Text.Json.Serialization;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Entities;

public enum IntegrationProvider
{
    LinkedIn,
    Calendly
}

public enum IntegrationStatus
{
    Connected,
    NeedsReconnect,
    WebhookError,
    Disconnected
}

public sealed class IntegrationConnection : IWorkspaceOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public IntegrationProvider Provider { get; set; }
    public string ExternalId { get; set; } = "";
    public string Name { get; set; } = "";
    public IntegrationStatus Status { get; set; } = IntegrationStatus.Connected;

    public string? LastError { get; set; }
    [JsonIgnore]
    public string? ProtectedAccessToken { get; set; }

    [JsonIgnore]
    public string? ProtectedRefreshToken { get; set; }

    public DateTimeOffset? TokenExpiresAt { get; set; }
    public string? SchedulingUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid OwnerId { get; set; } = WorkspaceScope.LegacyOwner;
}