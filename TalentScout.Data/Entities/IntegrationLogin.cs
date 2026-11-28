using TalentScout.Data.Persistence;

namespace TalentScout.Data.Entities;
public sealed class IntegrationLogin : IWorkspaceOwned
{
    public string StateHash { get; set; } = "";
    public IntegrationProvider Provider { get; set; }
    public string? ProtectedVerifier { get; set; }
    public Guid? ReconnectId { get; set; }
    public string? ReturnUrl { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public string? FailureReason { get; set; }
    public Guid OwnerId { get; set; } = WorkspaceScope.LegacyOwner;
}