using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;

namespace TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;

public sealed class UnipileLinkedInGateway(
    ILinkedInAccount accounts,
    IUnipileSearchApi search,
    IUnipileMessagingApi messaging,
    IOptions<UnipileLinkedInOptions> options,
    IUnipileProfilesApi profiles) : ILinkedInGateway
{
    public async Task<ProfileSearchResult> SearchAsync(ProfileSearch request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(options.Value.TestProfileIdentifier))
        {
            var profile = await profiles.GetAsync(await accounts.GetIdAsync(ct), options.Value.TestProfileIdentifier, ct);

            if (string.IsNullOrWhiteSpace(profile.ProviderId))
                throw new ApiException(502, "Unipile did not resolve the test profile identifier.");

            return new ProfileSearchResult([new LinkedInProfileReference(profile.ProviderId)], null);
        }

        var page = await search.SearchAsync(
            new UnipilePeopleSearchRequest(
                await accounts.GetIdAsync(ct),
                request.Query,
                request.LocationIds,
                request.Limit,
                request.Cursor),
            ct);

        if (page.Items is null || page.Items.Count > 100 || page.Items.Any(x => string.IsNullOrWhiteSpace(x.Id)))
            throw new ApiException(502, "Unipile returned an invalid LinkedIn search page.");

        return new ProfileSearchResult(
            page.Items.Select(x => new LinkedInProfileReference(x.Id)).ToList(),
            string.IsNullOrEmpty(page.Cursor) ? null : page.Cursor);
    }

    public async Task<SentMessage> SendAsync(OutgoingMessage message, CancellationToken ct)
    {
        var result = await messaging.SendAsync(
            new UnipileSendMessageRequest(
                await accounts.GetIdAsync(ct),
                message.RecipientId,
                message.Text,
                message.ChatId,
                options.Value.UseInMail),
            ct);
        var chatId = result.ChatId ?? message.ChatId;

        if (string.IsNullOrWhiteSpace(result.MessageId) || string.IsNullOrWhiteSpace(chatId))
            throw new ApiException(502, "Unipile did not confirm the message and chat identifiers.");

        return new SentMessage(UnipileIdentifiers.Message(await accounts.GetIdAsync(ct), result.MessageId), chatId);
    }
}