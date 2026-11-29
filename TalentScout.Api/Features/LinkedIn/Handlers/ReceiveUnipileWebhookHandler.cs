using System.Text.Json;
using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Connections;
using TalentScout.Api.Features.LinkedIn.Requests;
using TalentScout.Api.Features.LinkedIn.Responses;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.LinkedIn.Handlers;

public sealed class ReceiveUnipileWebhookHandler(
    ICurrentUser currentUser,
    ILinkedInWebhookRepository inbox,
    ILinkedInConversationRepository conversations,
    IValidator<UnipileWebhookRequest> validator,
    ILinkedInAccountHealth health,
    LinkedInAccountContext accounts,
    IIntegrationConnectionRepository connections)
{
    public async Task<Result<UnipileWebhookReceipt>> HandleAsync(UnipileWebhookRequest request, CancellationToken ct)
    {
        if (request.AccountStatus is { } account)
        {
            if (account.AccountType != "LINKEDIN")
                return Result<UnipileWebhookReceipt>.Forbidden();

            await accounts.SelectExternalAsync(account.AccountId, ct);
            var ready = account.Message is "OK" or "SYNC_SUCCESS";
            var unavailable = account.Message is "CREDENTIALS" or "ERROR" or "STOPPED" or "DELETED" or "CONNECTING";
            if (ready || unavailable)
                await connections.UpdateLinkedInStatusAsync(account.AccountId, ready ? IntegrationStatus.Connected : IntegrationStatus.NeedsReconnect, ct);

            if (account.Message is "OK" or "SYNC_SUCCESS")
                await health.ClearAsync(LinkedInRestrictionScope.Account, ct);
            else if (account.Message is "CREDENTIALS" or "ERROR" or "STOPPED" or "DELETED" or "CONNECTING")
                await health.BlockAsync(LinkedInRestrictionScope.Account, account.Message, "LinkedIn account is unavailable. Check or reconnect the account in Unipile.", null, ct);

            return Result<UnipileWebhookReceipt>.Success(new UnipileWebhookReceipt(true, "AccountStatusUpdated"));
        }

        if (await connections.FindByExternalIdAsync(IntegrationProvider.LinkedIn, request.AccountId, ct, currentUser.IsAuthenticated ? currentUser.Id : null) is null)
            return Result<UnipileWebhookReceipt>.Forbidden();

        if (request.Event == "new_relation" && request.AccountType == "LINKEDIN")
        {
            var relationValidation = await validator.ValidateAsync(request, rules => rules.IncludeRuleSets("Relation"), ct);

            if (!relationValidation.IsValid)
                return Result<UnipileWebhookReceipt>.Invalid(relationValidation.AsErrors());
            if (await conversations.FindByRecipientAsync(request.AccountId, request.UserProviderId!, ct, currentUser.IsAuthenticated ? currentUser.Id : null) is null)
                return Result<UnipileWebhookReceipt>.Success(new UnipileWebhookReceipt(false, "UnrelatedConnection"));

            var storedRelation = await inbox.TryAddAsync(
                new LinkedInWebhookEvent
                {
                    EventType = "new_relation", AccountId = request.AccountId, SenderId = request.UserProviderId!,
                    ExternalMessageId = UnipileIdentifiers.Message(request.AccountId, "relation:" + request.UserProviderId),
                    OccurredAt = DateTimeOffset.UtcNow
                },
                ct);

            return Result<UnipileWebhookReceipt>.Success(new UnipileWebhookReceipt(storedRelation, storedRelation ? "Stored" : "Duplicate"));
        }

        if (request.Event != "message_received" || request.AccountType != "LINKEDIN" || IsTrue(request.IsEvent) || IsTrue(request.IsGroup))
            return Result<UnipileWebhookReceipt>.Success(new UnipileWebhookReceipt(false, "IgnoredEvent"));

        var validation = await validator.ValidateAsync(request, ct);

        if (!validation.IsValid)
            return Result<UnipileWebhookReceipt>.Invalid(validation.AsErrors());
        if (IsTrue(request.IsSender) || request.Sender!.ProviderId == request.AccountInfo?.UserId)
            return Result<UnipileWebhookReceipt>.Success(new UnipileWebhookReceipt(false, "OutgoingMessage"));
        if (string.IsNullOrWhiteSpace(request.AccountInfo?.UserId) && !IsFalse(request.IsSender))
            return Result<UnipileWebhookReceipt>.Invalid(new ValidationError("AccountInfo", "Cannot determine message direction."));

        var stored = await inbox.TryAddAsync(
            new LinkedInWebhookEvent
            {
                AccountId = request.AccountId,
                ExternalMessageId = UnipileIdentifiers.Message(request.AccountId, request.MessageId),
                ChatId = request.ChatId,
                ProviderChatId = request.ProviderChatId,
                SenderId = request.Sender.ProviderId,
                Content = request.Message?.Trim() ?? "",
                HasAttachments = request.Attachments is { Count: > 0 },
                OccurredAt = request.Timestamp.ToUniversalTime()
            },
            ct);

        return Result<UnipileWebhookReceipt>.Success(new UnipileWebhookReceipt(stored, stored ? "Stored" : "Duplicate"));
    }

    private static bool IsTrue(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.True ||
               (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number == 1);
    }

    private static bool IsFalse(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.False ||
               (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number == 0);
    }
}