using System.Globalization;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;

namespace TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;

public sealed class UnipileAccountAuthentication(IUnipileAdministrationApi api, IOptions<UnipileLinkedInOptions> options) : ILinkedInAccountAuthentication
{
    public async Task<string> GetLoginUrlAsync(LinkedInLogin login, CancellationToken ct)
    {
        var result = await api.CreateHostedAuthLinkAsync(
            new UnipileHostedAuthRequest(
                login.ReconnectAccountId is null ? "create" : "reconnect",
                ["LINKEDIN"],
                options.Value.BaseUrl,
                login.ExpiresAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
                login.State,
                login.NotifyUrl,
                login.SuccessUrl,
                login.FailureUrl,
                login.ReconnectAccountId),
            ct);

        return Uri.TryCreate(result.Url, UriKind.Absolute, out var uri) && uri.Scheme == "https"
            ? result.Url
            : throw new ApiException(502, "Unipile returned an invalid login URL.");
    }

    public async Task<LinkedInAccount> GetAccountAsync(string id, CancellationToken ct)
    {
        var account = await api.GetAccountAsync(id, ct);

        return new LinkedInAccount(account.Id, account.Name ?? "LinkedIn", account.Type ?? "");
    }
}