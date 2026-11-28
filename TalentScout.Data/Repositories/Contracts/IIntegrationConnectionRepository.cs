using TalentScout.Data.ReadModels;
using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface IIntegrationConnectionRepository
{
    Task<List<IntegrationConnectionRecord>> ListAsync(CancellationToken ct);
    Task<List<IntegrationConnection>> GetConnectedAsync(IntegrationProvider provider, Guid? id, CancellationToken ct);
    Task<IntegrationConnection?> FindAsync(Guid id, CancellationToken ct);
    Task<IntegrationConnection?> FindByExternalIdAsync(IntegrationProvider provider, string externalId, CancellationToken ct);
    Task<bool> BelongsToAnotherOwnerAsync(IntegrationProvider provider, string externalId, Guid ownerId, CancellationToken ct);
    Task<Guid[]> GetOwnerIdsAsync(IntegrationProvider provider, string externalId, CancellationToken ct);
    void Add(IntegrationConnection connection);
    Task LockAsync(Guid id, CancellationToken ct);
    Task UpdateLinkedInStatusAsync(string accountId, IntegrationStatus status, CancellationToken ct);
    Task<bool> HasOtherSenderAsync(Guid campaignId, string externalId, CancellationToken ct);
    Task<bool> HasBookingLinksAsync(Guid campaignId, CancellationToken ct);
    Task DeleteExpiredLoginsAsync(DateTimeOffset before, CancellationToken ct);
    void AddLogin(IntegrationLogin login);
    Task<IntegrationLogin?> FindLoginAsync(string hash, IntegrationProvider provider, CancellationToken ct);
    Task<bool> ConsumeLoginAsync(string hash, CancellationToken ct);
    Task RecordLoginFailureAsync(string hash, string reason, CancellationToken ct);
}
