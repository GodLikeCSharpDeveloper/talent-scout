using TalentScout.Data.Entities;
using TalentScout.Data.ReadModels;

namespace TalentScout.Data.Repositories;

public interface IAdministrationRepository
{
    Task<List<AdminUserRecord>> GetUsersAsync(DateTimeOffset now, CancellationToken ct);
    Task<AdminUserRecord?> GetUserSummaryAsync(Guid id, DateTimeOffset now, CancellationToken ct);
    Task<List<AdminCampaignRecord>> GetCampaignsAsync(Guid ownerId, CancellationToken ct);
    Task<List<AdminActivityRecord>> GetActivityAsync(Guid ownerId, int take, CancellationToken ct);
    Task<List<AdminActionRecord>> GetActionsAsync(Guid? targetUserId, int skip, int take, CancellationToken ct);
    Task<ApplicationUser?> FindUserAsync(Guid id, CancellationToken ct);
    Task<List<Guid>> RevokeSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken ct);
    void Add(AdminAction action);
}