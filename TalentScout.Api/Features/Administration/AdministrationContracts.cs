using TalentScout.Data.Entities;
using TalentScout.Data.ReadModels;

namespace TalentScout.Api.Features.Administration;

public sealed record SetUserAccessRequest(bool Enabled, string? Reason = null);

public sealed record AdminSignInRequest(string? Login, string? Password);

public sealed record AdminUserDetail(
    AdminUserRecord User,
    IReadOnlyList<AdminConnectionView> Connections,
    IReadOnlyList<AdminCampaignRecord> Campaigns,
    IReadOnlyList<AdminActivityRecord> Activity,
    IReadOnlyList<AdminActionRecord> Actions);

public sealed record AdminConnectionView(
    Guid Id,
    IntegrationProvider Provider,
    string ExternalId,
    string Name,
    IntegrationStatus Status,
    string? LastError,
    DateTimeOffset CreatedAt,
    LinkedInAccountRestriction? Restriction);

public static class AdminActions
{
    public const string UserDisabled = "UserDisabled";
    public const string UserEnabled = "UserEnabled";
    public const string ConnectionDisconnected = "ConnectionDisconnected";
}