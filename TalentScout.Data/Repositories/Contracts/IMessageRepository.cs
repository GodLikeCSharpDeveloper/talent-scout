using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface IMessageRepository
{
    Task<Message?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<Message?> FindByExternalIdAsync(string externalId, CancellationToken ct, Guid? ownerId = null);
    Task<Message?> FindOutgoingAsync(Guid enrollmentId, MessageKind kind, CancellationToken ct, Guid? ownerId = null);
    Task<Message?> GetNextUnanalyzedReplyAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null);
    Task<List<Message>> GetHistoryAsync(Guid enrollmentId, DateTimeOffset through, CancellationToken ct, Guid? ownerId = null);
    Task<List<Message>> GetPageAsync(Guid enrollmentId, int skip, int take, CancellationToken ct, Guid? ownerId = null);
    Task<bool> TryClaimDeliveryAsync(Enrollment enrollment, Message message, DateTimeOffset now, int intervalSeconds, int dailyLimit, CancellationToken ct, Guid? ownerId = null);
    Task ReloadAsync(Message message, CancellationToken ct, Guid? ownerId = null);
    Task MarkDeliveryUnknownAsync(Guid messageId, CancellationToken ct, Guid? ownerId = null);
    Task<List<Message>> GetForSynchronizationAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null);
    Task<HashSet<string>> GetExistingExternalIdsAsync(IReadOnlyCollection<string> externalIds, CancellationToken ct, Guid? ownerId = null);
    Task<bool> ResetForRetryAsync(Guid messageId, CancellationToken ct, Guid? ownerId = null);
    void Add(Message message);
}