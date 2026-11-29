using TalentScout.Data.Entities;
using TalentScout.Data.ReadModels;

namespace TalentScout.Data.Repositories;

public interface IEnrollmentRepository
{
    Task<Enrollment?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<Enrollment?> FindByBookingTokenAsync(Guid token, CancellationToken ct);
    Task<Enrollment?> FindForCandidateAsync(Guid campaignId, Guid candidateId, CancellationToken ct, Guid? ownerId = null);
    Task<Enrollment?> GetDetailsAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<bool> ExistsAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<List<CampaignCandidateRecord>> GetCampaignPageAsync(CampaignCandidateQuery query, int skip, int take, CancellationToken ct, Guid? ownerId = null);
    Task<CampaignCandidatePage> GetCandidatePageAsync(CampaignCandidateQuery query, int page, int pageSize, CancellationToken ct, Guid? ownerId = null);
    Task<List<Guid>> GetPendingProfileIdsAsync(int limit, CancellationToken ct);
    Task<List<Guid>> GetPendingMessageIdsAsync(int limit, CancellationToken ct);
    Task<List<Guid>> GetPendingReplyIdsAsync(int limit, CancellationToken ct);
    Task ScheduleNextAttemptAsync(Guid id, DateTimeOffset nextAttempt, CancellationToken ct);
    Task ReloadAsync(Enrollment enrollment, CancellationToken ct, Guid? ownerId = null);
    Task<bool> TryAddAsync(Enrollment enrollment, CancellationToken ct, Guid? ownerId = null);
    Task<List<Enrollment>> GetSelectedAsync(Guid campaignId, IReadOnlyList<Guid> ids, CancellationToken ct, Guid? ownerId = null);
    void Add(Enrollment enrollment);
}