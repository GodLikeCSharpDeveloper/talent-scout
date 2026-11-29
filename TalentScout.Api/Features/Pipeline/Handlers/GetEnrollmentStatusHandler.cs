using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Pipeline.Responses;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Pipeline.Handlers;

public sealed class GetEnrollmentStatusHandler(ICurrentUser currentUser, IEnrollmentRepository enrollments, IInterviewRepository interviews)
{
    public async Task<Result<EnrollmentStatusResponse>> HandleAsync(Guid id, CancellationToken ct)
    {
        var enrollment = await enrollments.FindAsync(id, ct, currentUser.Id);

        if (enrollment is null)
            return Result<EnrollmentStatusResponse>.NotFound("Enrollment was not found.");

        var interview = await interviews.FindForEnrollmentAsync(id, ct, currentUser.Id);

        return Result<EnrollmentStatusResponse>.Success(
            new EnrollmentStatusResponse(
                enrollment.Id,
                enrollment.CampaignId,
                enrollment.CandidateId,
                enrollment.Status,
                enrollment.FitScore,
                enrollment.Assessment,
                enrollment.HasSentInitialMessage,
                enrollment.HasSentInvitation,
                enrollment.SearchBatchId,
                enrollment.ApprovalStatus,
                enrollment.ApprovedAt,
                enrollment.OutreachStartedAt,
                enrollment.InvitationApprovalStatus,
                enrollment.InvitationApprovedAt,
                interview?.StartsAt,
                interview?.EndsAt));
    }
}