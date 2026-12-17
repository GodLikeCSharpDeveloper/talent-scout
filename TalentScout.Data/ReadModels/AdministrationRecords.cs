using TalentScout.Data.Entities;

namespace TalentScout.Data.ReadModels;

public sealed record AdminUserRecord(
    Guid Id,
    string Name,
    string? Email,
    bool IsAdmin,
    DateTimeOffset? DisabledAt,
    string? DisabledReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSignInAt,
    int ActiveSessions,
    int Campaigns,
    int ActiveCampaigns,
    int Candidates,
    int MessagesSentLastWeek,
    IntegrationStatus? LinkedInStatus,
    IntegrationStatus? CalendlyStatus);

public sealed record AdminCampaignRecord(
    Guid Id,
    string Name,
    string JobTitle,
    CampaignStatus Status,
    DateTimeOffset CreatedAt,
    int Candidates,
    int MessagesSent,
    int Interviews);

public sealed record AdminActivityRecord(Guid CampaignId, string CampaignName, Guid? EnrollmentId, string Action, string Details, DateTimeOffset OccurredAt);

public sealed record AdminActionRecord(Guid Id, Guid ActorId, string ActorName, Guid TargetUserId, string TargetName, string Action, string Details, DateTimeOffset OccurredAt);