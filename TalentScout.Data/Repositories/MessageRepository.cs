using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Repositories;

public sealed class MessageRepository(AppDbContext db) : IMessageRepository
{
    public async Task<HashSet<string>> GetExistingExternalIdsAsync(IReadOnlyCollection<string> externalIds, CancellationToken ct, Guid? ownerId = null)
    {
        if (externalIds.Count == 0)
            return [];

        var existing = await Query(ownerId).Where(x => x.ExternalId != null && externalIds.Contains(x.ExternalId))
            .Select(x => x.ExternalId!).ToListAsync(ct);

        return existing.ToHashSet(StringComparer.Ordinal);
    }

    public Task<List<Message>> GetForSynchronizationAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).Where(x => x.EnrollmentId == enrollmentId).ToListAsync(ct);
    }

    public async Task<bool> ResetForRetryAsync(Guid messageId, CancellationToken ct, Guid? ownerId = null)
    {
        var reset = await Query(ownerId).Where(x => x.Id == messageId && (x.Delivery == DeliveryStatus.Unknown || x.Delivery == DeliveryStatus.Sending))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Delivery, DeliveryStatus.Pending).SetProperty(x => x.Version, Guid.NewGuid()), ct);
        var tracked = db.Messages.Local.FirstOrDefault(x => x.Id == messageId);
        if (tracked is not null)
            await db.Entry(tracked).ReloadAsync(ct);

        return reset == 1;
    }

    public async Task<Message?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return await Query(ownerId).SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<Message?> FindByExternalIdAsync(string externalId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).SingleOrDefaultAsync(x => x.ExternalId == externalId, ct);
    }

    public Task<Message?> FindOutgoingAsync(Guid enrollmentId, MessageKind kind, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).SingleOrDefaultAsync(x => x.EnrollmentId == enrollmentId && x.Kind == kind, ct);
    }

    public Task<Message?> GetNextUnanalyzedReplyAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).Where(x => x.EnrollmentId == enrollmentId && x.Kind == MessageKind.Reply && !x.Analyzed && !x.IsDeleted)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
    }

    public Task<List<Message>> GetHistoryAsync(Guid enrollmentId, DateTimeOffset through, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AsNoTracking().Where(x => x.EnrollmentId == enrollmentId && x.CreatedAt <= through && !x.IsDeleted)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
    }

    public Task<List<Message>> GetPageAsync(Guid enrollmentId, int skip, int take, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AsNoTracking().Where(x => x.EnrollmentId == enrollmentId).OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    }

    public void Add(Message message)
    {
        db.Messages.Add(message);
    }

    public Task ReloadAsync(Message message, CancellationToken ct, Guid? ownerId = null)
    {
        return db.Entry(message).ReloadAsync(ct);
    }

    public async Task MarkDeliveryUnknownAsync(Guid messageId, CancellationToken ct, Guid? ownerId = null)
    {
        await Query(ownerId).Where(x => x.Id == messageId && x.Delivery == DeliveryStatus.Sending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Delivery, DeliveryStatus.Unknown).SetProperty(x => x.Version, Guid.NewGuid()), ct);
    }

    public async Task<bool> TryClaimDeliveryAsync(Enrollment enrollment, Message message, DateTimeOffset now, int intervalSeconds, int dailyLimit, CancellationToken ct, Guid? ownerId = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var acquired = await db.Campaigns.Where(x => x.Id == enrollment.CampaignId &&
                                                     (x.Status == CampaignStatus.Active ||
                                                      (message.Kind == MessageKind.Initial && x.Status == CampaignStatus.Draft && x.AutoApproveCandidates)) &&
                                                     (x.NextOutboundAt == null || x.NextOutboundAt <= now))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextOutboundAt, now.AddSeconds(intervalSeconds)), ct);

        if (acquired == 0)
            return false;

        if (await db.LinkedInConversations.AnyAsync(x => x.EnrollmentId == enrollment.Id && x.SynchronizationLeaseUntil > now, ct))
            return false;

        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var attempts = await Query(ownerId).CountAsync(
            x => x.AttemptedAt >= dayStart &&
                 db.Enrollments.Any(e => e.Id == x.EnrollmentId && e.CampaignId == enrollment.CampaignId),
            ct);

        if (attempts >= dailyLimit)
            return false;

        await db.Entry(enrollment.Campaign).ReloadAsync(ct);
        await db.Entry(enrollment).ReloadAsync(ct);

        if (enrollment.ApprovalStatus == OutreachApprovalStatus.Excluded)
            return false;

        var approved = message.Kind switch
        {
            MessageKind.Initial => enrollment.Campaign.AutoApproveCandidates ||
                                   (enrollment.ApprovalStatus == OutreachApprovalStatus.Approved && enrollment.OutreachStartedAt.HasValue),
            MessageKind.Invitation => enrollment.InvitationApprovalStatus != InvitationApprovalStatus.Rejected &&
                                      (enrollment.Campaign.AutoApproveInterviewInvitations || enrollment.InvitationApprovalStatus == InvitationApprovalStatus.Approved),
            _ => false
        };

        if (!approved)
            return false;

        if (await db.LinkedInWebhookEvents.AnyAsync(
                x => x.ProcessedAt == null &&
                     db.LinkedInConversations.Any(c => c.EnrollmentId == enrollment.Id && c.AccountId == x.AccountId &&
                                                       (c.ChatId == x.ChatId || c.RecipientId == x.SenderId)),
                ct))
            return false;

        var canSend = message.Kind switch
        {
            MessageKind.Initial => enrollment.Status == CandidateStatus.Screened && !enrollment.HasSentInitialMessage,
            MessageKind.Invitation => enrollment.HasSentInitialMessage && enrollment.Status == CandidateStatus.Interested && !enrollment.HasSentInvitation,
            _ => false
        };

        if (!canSend)
            return false;
        if (await Query(ownerId).AnyAsync(x => x.EnrollmentId == enrollment.Id && x.Kind == MessageKind.Reply && !x.Analyzed, ct))
            return false;
        if (await db.Interviews.AnyAsync(x => x.EnrollmentId == enrollment.Id, ct))
            return false;

        var version = enrollment.Version;
        var enrollmentClaimed = await db.Enrollments.Where(x => x.Id == enrollment.Id && x.Version == version)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Version, Guid.NewGuid()), ct);

        if (enrollmentClaimed == 0)
            return false;

        await db.Entry(enrollment).ReloadAsync(ct);

        var claimed = await Query(ownerId).Where(x => x.Id == message.Id && x.Delivery == DeliveryStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Delivery, DeliveryStatus.Sending).SetProperty(x => x.AttemptedAt, now).SetProperty(x => x.Version, Guid.NewGuid()), ct);

        if (claimed == 0)
            return false;

        if (enrollment.Campaign.Status == CampaignStatus.Draft)
        {
            await db.Campaigns.Where(x => x.Id == enrollment.CampaignId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.Status, CampaignStatus.Active)
                        .SetProperty(x => x.Version, Guid.NewGuid()),
                    ct);
            await db.Entry(enrollment.Campaign).ReloadAsync(ct);
        }

        if (message.Kind == MessageKind.Initial && enrollment.Campaign.AutoApproveCandidates && enrollment.ApprovalStatus != OutreachApprovalStatus.Approved)
        {
            await db.Enrollments.Where(x => x.Id == enrollment.Id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.ApprovalStatus, OutreachApprovalStatus.Automatic)
                        .SetProperty(x => x.ApprovedAt, x => x.ApprovedAt ?? now)
                        .SetProperty(x => x.OutreachStartedAt, x => x.OutreachStartedAt ?? now)
                        .SetProperty(x => x.Version, Guid.NewGuid()),
                    ct);
            await db.Entry(enrollment).ReloadAsync(ct);
        }

        if (message.Kind == MessageKind.Invitation && enrollment.Campaign.AutoApproveInterviewInvitations &&
            enrollment.InvitationApprovalStatus != InvitationApprovalStatus.Approved)
        {
            await db.Enrollments.Where(x => x.Id == enrollment.Id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.InvitationApprovalStatus, InvitationApprovalStatus.Automatic)
                        .SetProperty(x => x.InvitationApprovedAt, x => x.InvitationApprovedAt ?? now)
                        .SetProperty(x => x.Version, Guid.NewGuid()),
                    ct);
            await db.Entry(enrollment).ReloadAsync(ct);
        }

        await transaction.CommitAsync(ct);

        return true;
    }

    private IQueryable<Message> Query(Guid? ownerId)
    {
        return db.Messages.Where(x => ownerId == null || db.Enrollments.Any(e => e.Id == x.EnrollmentId && e.Campaign.OwnerId == ownerId));
    }
}