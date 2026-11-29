using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface ILinkedInConversationRepository
{
    Task<LinkedInConversation?> FindForEnrollmentAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null);
    Task<LinkedInConversation?> FindByChatAsync(string accountId, string chatId, CancellationToken ct, Guid? ownerId = null);
    Task<LinkedInConversation?> FindByRecipientAsync(string accountId, string recipientId, CancellationToken ct, Guid? ownerId = null);
    Task<LinkedInConversation> ReserveAsync(Guid enrollmentId, string accountId, string recipientId, CancellationToken ct, Guid? ownerId = null);
    Task<bool> TryClaimInvitationAsync(Guid id, Enrollment enrollment, DateTimeOffset now, int intervalSeconds, int dailyLimit, CancellationToken ct, Guid? ownerId = null);
    Task CompleteInvitationAsync(Guid id, string? invitationId, DeliveryStatus delivery, CancellationToken ct, Guid? ownerId = null);
    Task<List<Guid>> GetSynchronizationIdsAsync(string? accountId, int limit, CancellationToken ct);
    Task DeferSynchronizationAsync(Guid enrollmentId, DateTimeOffset next, string error, CancellationToken ct);
    Task<bool> TryAcquireSynchronizationAsync(Guid id, DateTimeOffset now, CancellationToken ct, Guid? ownerId = null);
    Task ReleaseSynchronizationAsync(Guid id, DateTimeOffset leaseUntil, DateTimeOffset next, string error, CancellationToken ct, Guid? ownerId = null);
    Task<bool> ResetInvitationForRetryAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
}