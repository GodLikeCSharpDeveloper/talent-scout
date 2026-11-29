using FluentValidation;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Features.Pipeline;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Conversations.Handlers;

public sealed class MessageDispatcher(ICurrentUser currentUser, LinkedInAccountContext accounts, IEnrollmentRepository enrollments, IMessageRepository messages, IAuditRepository audit, IUnitOfWork unitOfWork, ILinkedInGateway linkedIn, IOptions<PipelineOptions> options, IValidator<SentMessage> validator, ILinkedInConversationRepository conversations, ILinkedInContacts contacts, IOptions<UnipileLinkedInOptions> linkedInOptions, ILinkedInAccountHealth health)
{
    public async Task DispatchAsync(Enrollment enrollment, Message message, CancellationToken ct)
    {
        await accounts.SelectCampaignAsync(enrollment.Campaign, ct);

        if (!linkedInOptions.Value.IsConfigured)
            throw new ApiException(503, "LinkedIn provider is not configured.");

        if (message.Delivery != DeliveryStatus.Pending)
            return;

        await health.GuardAsync(LinkedInRestrictionScope.Messages, ct);

        LinkedInConversation? conversation = null;
        if (!string.IsNullOrWhiteSpace(await accounts.GetIdAsync(ct)))
        {
            var accountId = await accounts.GetIdAsync(ct);
            conversation = await conversations.ReserveAsync(enrollment.Id, accountId, enrollment.Candidate.ExternalId, ct, currentUser.IsAuthenticated ? currentUser.Id : null);

            if (conversation.EnrollmentId != enrollment.Id || conversation.AccountId != accountId)
                throw new ApiException(409, "This LinkedIn conversation is already assigned to another campaign.");

            if (conversation.ChatId is null && conversation.ConnectionConfirmedAt is null)
            {
                var contact = await contacts.GetStatusAsync(enrollment.Candidate.ExternalId, ct);
                if (!contact.CanMessage)
                {
                    await enrollments.ScheduleNextAttemptAsync(enrollment.Id, DateTimeOffset.UtcNow.AddHours(6), ct);

                    throw new ApiException(409, "Candidate is not a LinkedIn connection. Send a connection request and wait for acceptance, or enable InMail.");
                }
            }
        }

        var now = DateTimeOffset.UtcNow;

        if (!await messages.TryClaimDeliveryAsync(
                enrollment,
                message,
                now,
                options.Value.MinimumSendIntervalSeconds,
                options.Value.MaximumDailyMessagesPerCampaign,
                ct,
                currentUser.IsAuthenticated ? currentUser.Id : null))
            return;

        await messages.ReloadAsync(message, ct, currentUser.IsAuthenticated ? currentUser.Id : null);
        try
        {
            var sent = await linkedIn.SendAsync(new OutgoingMessage(enrollment.Candidate.ExternalId, message.Content, message.Id.ToString(), conversation?.ChatId), ct);

            if (sent is null || !(await validator.ValidateAsync(sent, ct)).IsValid)
                throw new ApiException(502, "LinkedIn returned an invalid message identifier.");

            if (conversation is not null)
            {
                conversation.ChatId = sent.ChatId ?? conversation.ChatId;
                conversation.ProviderChatId = sent.ProviderChatId ?? conversation.ProviderChatId;
            }

            message.ExternalId = sent.ExternalId.Trim();
            message.Delivery = DeliveryStatus.Sent;
            message.SentAt = DateTimeOffset.UtcNow;
            await enrollments.ReloadAsync(enrollment, ct, currentUser.IsAuthenticated ? currentUser.Id : null);
            if (message.Kind == MessageKind.Initial)
            {
                enrollment.HasSentInitialMessage = true;
                if (enrollment.Status == CandidateStatus.Screened)
                    enrollment.Status = CandidateStatus.AwaitingReply;
            }
            else
            {
                enrollment.HasSentInvitation = true;
                if (enrollment.Status == CandidateStatus.Interested)
                    enrollment.Status = CandidateStatus.InterviewInvitationSent;
            }

            audit.Add(enrollment.CampaignId, enrollment.Id, "MessageSent", message.Kind.ToString());
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception exception)
        {
            unitOfWork.Clear();
            await messages.MarkDeliveryUnknownAsync(message.Id, CancellationToken.None, currentUser.IsAuthenticated ? currentUser.Id : null);
            audit.Add(enrollment.CampaignId, enrollment.Id, "DeliveryOutcomeUnknown", message.Id.ToString());
            await unitOfWork.SaveChangesAsync(CancellationToken.None);

            throw new ApiException(
                503,
                (exception is ApiException ? exception.Message + " " : "") +
                "Delivery outcome is unknown. Reconcile with the provider before taking further action.",
                (exception as ApiException)?.RetryAt,
                exception);
        }
    }
}