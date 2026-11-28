using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;

namespace TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;

public sealed class UnipileAdministrationApi(IUnipileHttpClient http) : IUnipileAdministrationApi
{
    public Task<UnipileAccount> GetAccountAsync(string id, CancellationToken ct)
    {
        return http.GetAsync<UnipileAccount>("accounts/" + Uri.EscapeDataString(id), ct);
    }

    public Task<UnipileHostedAuthUrl> CreateHostedAuthLinkAsync(UnipileHostedAuthRequest request, CancellationToken ct)
    {
        return http.PostAsync<UnipileHostedAuthUrl>("hosted/accounts/link", request, ct);
    }

    public Task<UnipilePage<UnipileAccount>> GetAccountsAsync(string? cursor, CancellationToken ct)
    {
        return http.GetAsync<UnipilePage<UnipileAccount>>(PagePath("accounts", cursor), ct);
    }

    public Task<UnipilePage<UnipileRegisteredWebhook>> GetWebhooksAsync(string? cursor, CancellationToken ct)
    {
        return http.GetAsync<UnipilePage<UnipileRegisteredWebhook>>(PagePath("webhooks", cursor), ct);
    }

    public Task<UnipileWebhookResponse> CreateWebhookAsync(UnipileWebhookCreateRequest request, CancellationToken ct)
    {
        return http.PostAsync<UnipileWebhookResponse>("webhooks", request, ct);
    }

    private static string PagePath(string resource, string? cursor)
    {
        return resource + "?limit=100" + (string.IsNullOrEmpty(cursor) ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
    }
}