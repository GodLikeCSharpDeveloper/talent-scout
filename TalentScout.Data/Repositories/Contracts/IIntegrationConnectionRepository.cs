using TalentScout.Data.Entities;
using TalentScout.Data.ReadModels;

namespace TalentScout.Data.Repositories;

public interface IIntegrationConnectionRepository
{
    Task<List<IntegrationConnectionRecord>> ListAsync(CancellationToken ct, Guid? ownerId = null);
    Task<List<IntegrationConnection>> GetConnectedAsync(IntegrationProvider provider, Guid? id, CancellationToken ct, Guid? ownerId = null);
    Task<bool> HasActiveAsync(IntegrationProvider provider, Guid? exceptId, CancellationToken ct, Guid? ownerId = null);
    Task<IntegrationConnection?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<IntegrationConnection?> FindByExternalIdAsync(IntegrationProvider provider, string externalId, CancellationToken ct, Guid? ownerId = null);
    Task<bool> BelongsToAnotherOwnerAsync(IntegrationProvider provider, string externalId, Guid ownerId, CancellationToken ct);
    Task<Guid[]> GetOwnerIdsAsync(IntegrationProvider provider, string externalId, CancellationToken ct);
    void Add(IntegrationConnection connection);
    Task LockAsync(Guid id, CancellationToken ct);
    Task UpdateLinkedInStatusAsync(string accountId, IntegrationStatus status, CancellationToken ct);
    Task<bool> HasOtherSenderAsync(Guid campaignId, string externalId, CancellationToken ct, Guid? ownerId = null);
    Task<bool> HasBookingLinksAsync(Guid campaignId, CancellationToken ct, Guid? ownerId = null);
    Task DeleteExpiredLoginsAsync(DateTimeOffset before, CancellationToken ct);
    void AddLogin(IntegrationLogin login);
    Task<IntegrationLogin?> FindLoginAsync(string hash, IntegrationProvider provider, CancellationToken ct);
    Task<bool> ConsumeLoginAsync(string hash, CancellationToken ct);
    Task RecordLoginFailureAsync(string hash, string reason, CancellationToken ct);
}