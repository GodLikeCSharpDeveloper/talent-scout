using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using TalentScout.Data.ReadModels;

namespace TalentScout.Data.Repositories;

public sealed class EnrollmentRepository(AppDbContext db) : IEnrollmentRepository
{
    private static readonly LinkedInConnectionState[] SettledStates =
        [LinkedInConnectionState.Connected, LinkedInConnectionState.Withdrawn, LinkedInConnectionState.Declined, LinkedInConnectionState.Inactive];

    private static readonly string[] FailedAttemptActions = ["ProcessingFailed", "LinkedInConnectionRequestUnknown", "DeliveryOutcomeUnknown"];

    public Task<Enrollment?> FindByBookingTokenAsync(Guid token, CancellationToken ct)
    {
        return db.Enrollments.SingleOrDefaultAsync(x => x.InterviewBookingToken == token, ct);
    }

    public async Task<Enrollment?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return await Query(ownerId).SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<Enrollment?> FindForCandidateAsync(Guid campaignId, Guid candidateId, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).SingleOrDefaultAsync(x => x.CampaignId == campaignId && x.CandidateId == candidateId, ct);
    }

    public Task<Enrollment?> GetDetailsAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).Include(x => x.Campaign).Include(x => x.Candidate)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).AnyAsync(x => x.Id == id, ct);
    }

    public Task<List<CampaignCandidateRecord>> GetCampaignPageAsync(CampaignCandidateQuery query, int skip, int take, CancellationToken ct, Guid? ownerId = null)
    {
        return SortCandidates(ReadCandidateRecords(FilterCandidates(query, ownerId)), query).Skip(skip).Take(take).ToListAsync(ct);
    }

    public async Task<CampaignCandidatePage> GetCandidatePageAsync(CampaignCandidateQuery query, int page, int pageSize, CancellationToken ct, Guid? ownerId = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var filtered = FilterCandidates(query, ownerId);
        var total = await filtered.CountAsync(ct);
        var currentPage = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
        var items = await SortCandidates(ReadCandidateRecords(filtered), query).Skip((currentPage - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        await transaction.CommitAsync(ct);

        return new CampaignCandidatePage(items, total, currentPage, pageSize);
    }

    public Task<List<Guid>> GetPendingProfileIdsAsync(int limit, CancellationToken ct)
    {
        var profiles = ReadyForPipeline()
            .Where(x => x.Status == CandidateStatus.Found)
            .Where(x => x.Campaign.Status == CampaignStatus.Draft || x.Campaign.Status == CampaignStatus.Active);

        return TakePendingIdsAsync(profiles, limit, ct);
    }

    public Task<List<Guid>> GetPendingMessageIdsAsync(int limit, CancellationToken ct)
    {
        var ready = ReadyForPipeline()
            .Where(x => !db.Messages.Any(m => m.EnrollmentId == x.Id && m.Kind == MessageKind.Reply && !m.Analyzed));

        var firstContacts = ready
            .Where(x => x.Status == CandidateStatus.Screened)
            .Where(x => x.Campaign.Status == CampaignStatus.Active || (x.Campaign.Status == CampaignStatus.Draft && x.Campaign.AutoApproveCandidates))
            .Where(x => x.Campaign.AutoApproveCandidates || (x.ApprovalStatus == OutreachApprovalStatus.Approved && x.OutreachStartedAt != null));

        var interviewInvitations = ready
            .Where(x => x.Status == CandidateStatus.Interested && x.Campaign.Status == CampaignStatus.Active)
            .Where(x => x.InvitationApprovalStatus != InvitationApprovalStatus.Rejected)
            .Where(x => x.Campaign.AutoApproveInterviewInvitations || x.InvitationApprovalStatus == InvitationApprovalStatus.Approved);

        return TakePendingIdsAsync(firstContacts.Union(interviewInvitations), limit, ct);
    }

    public Task<List<Guid>> GetPendingReplyIdsAsync(int limit, CancellationToken ct)
    {
        var replies = db.Enrollments.AsNoTracking()
            .Where(x => x.ApprovalStatus != OutreachApprovalStatus.Excluded)
            .Where(x => db.Users.Any(u => u.Id == x.Campaign.OwnerId && u.DisabledAt == null))
            .Where(x => x.Campaign.Status == CampaignStatus.Active && x.HasSentInitialMessage)
            .Where(x => db.Messages.Any(m => m.EnrollmentId == x.Id && m.Kind == MessageKind.Reply && !m.Analyzed));

        return TakePendingIdsAsync(replies, limit, ct);
    }

    public async Task ScheduleNextAttemptAsync(Guid id, DateTimeOffset nextAttempt, CancellationToken ct)
    {
        await db.Enrollments.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextContactAt, x => x.NextContactAt > nextAttempt ? x.NextContactAt : nextAttempt), ct);
    }

    public Task ReloadAsync(Enrollment enrollment, CancellationToken ct, Guid? ownerId = null)
    {
        return db.Entry(enrollment).ReloadAsync(ct);
    }

    public Task<List<Enrollment>> GetSelectedAsync(Guid campaignId, IReadOnlyList<Guid> ids, CancellationToken ct, Guid? ownerId = null)
    {
        return Query(ownerId).Where(x => x.CampaignId == campaignId && ids.Contains(x.Id)).ToListAsync(ct);
    }

    public async Task<bool> TryAddAsync(Enrollment enrollment, CancellationToken ct, Guid? ownerId = null)
    {
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync(
            $@"
            INSERT INTO ""Enrollments"" (""Id"", ""CampaignId"", ""CandidateId"", ""SearchBatchId"", ""Status"",
                ""ApprovalStatus"", ""ApprovedAt"", ""OutreachStartedAt"", ""InvitationApprovalStatus"", ""InvitationApprovedAt"", ""FitScore"", ""Assessment"",
                ""HasSentInitialMessage"", ""HasSentInvitation"", ""NextContactAt"", ""CreatedAt"", ""Version"")
            VALUES ({enrollment.Id}, {enrollment.CampaignId}, {enrollment.CandidateId}, {enrollment.SearchBatchId}, {(int)enrollment.Status},
                {(int)enrollment.ApprovalStatus}, {enrollment.ApprovedAt}, {enrollment.OutreachStartedAt}, {(int)enrollment.InvitationApprovalStatus}, {enrollment.InvitationApprovedAt}, {enrollment.FitScore}, {enrollment.Assessment},
                {enrollment.HasSentInitialMessage}, {enrollment.HasSentInvitation}, {enrollment.NextContactAt}, {enrollment.CreatedAt}, {enrollment.Version})
            ON CONFLICT (""CampaignId"", ""CandidateId"") DO NOTHING",
            ct);

        return inserted == 1;
    }

    public void Add(Enrollment enrollment)
    {
        db.Enrollments.Add(enrollment);
    }

    private IQueryable<Enrollment> FilterCandidates(CampaignCandidateQuery filter, Guid? ownerId)
    {
        var query = Query(ownerId).AsNoTracking().Where(x => x.CampaignId == filter.CampaignId);
        if (filter.Status.HasValue)
            query = query.Where(x => x.Status == filter.Status);
        if (filter.SearchBatchId.HasValue)
            query = query.Where(x => x.SearchBatchId == filter.SearchBatchId);
        if (filter.ApprovalStatus.HasValue)
            query = query.Where(x => x.ApprovalStatus == filter.ApprovalStatus);
        if (filter.InvitationApprovalStatus.HasValue)
            query = query.Where(x => x.InvitationApprovalStatus == filter.InvitationApprovalStatus);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.ToLowerInvariant();
            query = query.Where(x => x.Candidate.Name.ToLower().Contains(search));
        }

        if (filter.NeedsDecision)
        {
            query = query.Where(x => x.Status == CandidateStatus.NeedsReview ||
                                     (x.Status == CandidateStatus.Screened && !x.HasSentInitialMessage && x.ApprovalStatus == OutreachApprovalStatus.Pending && !x.Campaign.AutoApproveCandidates) ||
                                     (x.Status == CandidateStatus.Interested && x.HasSentInitialMessage && !x.HasSentInvitation && x.ApprovalStatus != OutreachApprovalStatus.Excluded &&
                                      x.InvitationApprovalStatus == InvitationApprovalStatus.Pending && !x.Campaign.AutoApproveInterviewInvitations));
        }

        return query;
    }

    private static IOrderedQueryable<CampaignCandidateRecord> SortCandidates(IQueryable<CampaignCandidateRecord> query, CampaignCandidateQuery sort)
    {
        var ordered = sort.SortBy switch
        {
            CandidateSortField.Name => sort.Descending ? query.OrderByDescending(x => x.Name.ToLower()) : query.OrderBy(x => x.Name.ToLower()),
            CandidateSortField.Status => sort.Descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
            CandidateSortField.FirstContact => SortFirstContact(query, sort.Descending),
            CandidateSortField.LinkedInStatus => sort.Descending ? query.OrderByDescending(x => x.LinkedInStatus) : query.OrderBy(x => x.LinkedInStatus),
            _ => sort.Descending ? query.OrderBy(x => x.FitScore == null).ThenByDescending(x => x.FitScore) : query.OrderBy(x => x.FitScore == null).ThenBy(x => x.FitScore)
        };

        return ordered.ThenBy(x => x.Id);
    }

    private static IOrderedQueryable<CampaignCandidateRecord> SortFirstContact(IQueryable<CampaignCandidateRecord> query, bool descending)
    {
        Expression<Func<CampaignCandidateRecord, int>> stage = x => x.HasSentInitialMessage ? 3 :
            x.ApprovalStatus == OutreachApprovalStatus.Excluded ? 4 :
            x.ApprovalStatus == OutreachApprovalStatus.Approved ? 2 :
            x.ApprovalStatus == OutreachApprovalStatus.Automatic ? 1 : 0;

        return descending ? query.OrderByDescending(stage) : query.OrderBy(stage);
    }

    private IQueryable<CampaignCandidateRecord> ReadCandidateRecords(IQueryable<Enrollment> query)
    {
        var rows = query.Select(x => new
        {
            Enrollment = x,
            x.Candidate,
            Conversation = x.LinkedInConversation,
            MessageOutcomeUnknown = db.Messages.Any(m => m.EnrollmentId == x.Id && m.Delivery == DeliveryStatus.Unknown),
            MessageSending = db.Messages.Any(m => m.EnrollmentId == x.Id && m.Delivery == DeliveryStatus.Sending),
            LastFailedAttemptAt = db.AuditEvents.Where(a => a.EnrollmentId == x.Id && FailedAttemptActions.Contains(a.Action))
                .OrderByDescending(a => a.OccurredAt).Select(a => (DateTimeOffset?)a.OccurredAt).FirstOrDefault(),
            Interview = db.Interviews.FirstOrDefault(i => i.EnrollmentId == x.Id)
        });

        return rows.Select(r => new CampaignCandidateRecord
        {
            Id = r.Enrollment.Id,
            CandidateId = r.Enrollment.CandidateId,
            Name = r.Candidate.Name,
            ProfileUrl = r.Candidate.ProfileUrl,
            Status = r.Enrollment.Status,
            FitScore = r.Enrollment.FitScore,
            Assessment = r.Enrollment.Assessment,
            HasSentInitialMessage = r.Enrollment.HasSentInitialMessage,
            HasSentInvitation = r.Enrollment.HasSentInvitation,
            SearchBatchId = r.Enrollment.SearchBatchId,
            ApprovalStatus = r.Enrollment.ApprovalStatus,
            ApprovedAt = r.Enrollment.ApprovedAt,
            OutreachStartedAt = r.Enrollment.OutreachStartedAt,
            InvitationApprovalStatus = r.Enrollment.InvitationApprovalStatus,
            InvitationApprovedAt = r.Enrollment.InvitationApprovedAt,
            NextContactAt = r.Enrollment.NextContactAt,
            LastFailedAttemptAt = r.LastFailedAttemptAt,
            ProviderChatId = r.Conversation == null ? null : r.Conversation.ProviderChatId,
            ConnectionRequestDelivery = r.Conversation == null ? null : r.Conversation.ConnectionRequestDelivery,
            ConnectionState = r.Conversation == null ? null : r.Conversation.ConnectionState,
            LastSynchronizedAt = r.Conversation == null ? null : r.Conversation.LastSynchronizedAt,
            SynchronizationError = r.Conversation == null ? null : r.Conversation.SynchronizationError,
            InterviewStartsAt = r.Interview == null ? null : r.Interview.StartsAt,
            InterviewEndsAt = r.Interview == null ? null : r.Interview.EndsAt,
            RetryRequiresConfirmation = r.MessageOutcomeUnknown || r.MessageSending ||
                                        (r.Conversation != null && !SettledStates.Contains(r.Conversation.ConnectionState) &&
                                         (r.Conversation.ConnectionRequestDelivery == DeliveryStatus.Unknown || r.Conversation.ConnectionRequestDelivery == DeliveryStatus.Sending)),
            LinkedInStatus =
                r.Enrollment.Status == CandidateStatus.InterviewBooked
                    ? LinkedInOutreachStatus.InterviewBooked
                    : r.MessageOutcomeUnknown || (r.Conversation != null && (r.Conversation.SynchronizationError != null ||
                                                                             (!SettledStates.Contains(r.Conversation.ConnectionState) &&
                                                                              (r.Conversation.ConnectionState == LinkedInConnectionState.ActionRequired || r.Conversation.ConnectionRequestDelivery == DeliveryStatus.Unknown))))
                        ? LinkedInOutreachStatus.Failed
                        : r.Conversation != null && r.Conversation.ConnectionState == LinkedInConnectionState.Withdrawn
                            ? LinkedInOutreachStatus.Withdrawn
                            : r.Conversation != null && r.Conversation.ConnectionState == LinkedInConnectionState.Declined
                                ? LinkedInOutreachStatus.Declined
                                : r.Conversation != null && r.Conversation.ConnectionState == LinkedInConnectionState.Inactive
                                    ? LinkedInOutreachStatus.Inactive
                                    : r.MessageSending || (r.Conversation != null && r.Conversation.ConnectionRequestDelivery == DeliveryStatus.Sending)
                                        ? LinkedInOutreachStatus.Sending
                                        : r.Enrollment.HasSentInvitation
                                            ? LinkedInOutreachStatus.InterviewLinkSent
                                            : r.Enrollment.HasSentInitialMessage
                                                ? LinkedInOutreachStatus.Conversation
                                                : r.Conversation != null && r.Conversation.ConnectionState == LinkedInConnectionState.Connected
                                                    ? LinkedInOutreachStatus.Connected
                                                    : r.Conversation != null && (r.Conversation.ConnectionState == LinkedInConnectionState.Pending || r.Conversation.ConnectionRequestDelivery == DeliveryStatus.Sent)
                                                        ? LinkedInOutreachStatus.Pending
                                                        : LinkedInOutreachStatus.NotStarted
        });
    }

    private IQueryable<Enrollment> ReadyForPipeline()
    {
        var now = DateTimeOffset.UtcNow;

        return db.Enrollments.AsNoTracking()
            .Where(x => x.ApprovalStatus != OutreachApprovalStatus.Excluded)
            .Where(x => db.Users.Any(u => u.Id == x.Campaign.OwnerId && u.DisabledAt == null))
            .Where(x => x.NextContactAt == null || x.NextContactAt <= now);
    }

    private static Task<List<Guid>> TakePendingIdsAsync(IQueryable<Enrollment> query, int limit, CancellationToken ct)
    {
        return query.OrderBy(x => x.NextContactAt ?? x.CreatedAt).ThenBy(x => x.Id).Take(limit).Select(x => x.Id).ToListAsync(ct);
    }

    private IQueryable<Enrollment> Query(Guid? ownerId)
    {
        return db.Enrollments.Where(x => ownerId == null || x.Campaign.OwnerId == ownerId);
    }
}