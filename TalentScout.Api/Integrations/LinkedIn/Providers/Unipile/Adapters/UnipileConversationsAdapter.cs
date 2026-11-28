using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;

namespace TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;

public sealed class UnipileConversationsAdapter(ILinkedInAccount accounts, IUnipileMessagingApi messaging) : ILinkedInConversations
{
    public async Task<LinkedInChat> GetChatAsync(string chatId, CancellationToken ct)
    {
        var chat = await messaging.GetChatAsync(await accounts.GetIdAsync(ct), chatId, ct);

        if (chat.AccountId != await accounts.GetIdAsync(ct) || string.IsNullOrWhiteSpace(chat.Id))
            throw new ApiException(502, "Unipile returned a chat from another account.");

        return new LinkedInChat(chat.AccountId, chat.Id, chat.ProviderId, chat.AttendeeProviderId);
    }
}