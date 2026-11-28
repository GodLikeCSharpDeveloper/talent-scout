using System.Security.Claims;
using System.Text.Json.Serialization;
using TalentScout.Api.Features.Authentication;

namespace TalentScout.Api.Integrations.LinkedIn.Authentication;

public sealed class LinkedInOpenIdClient(HttpClient http, IOptions<AuthenticationOptions> options, LinkedInIdentityValidator identities)
{
    public async Task<ClaimsPrincipal> AuthenticateAsync(string code, string redirectUri, string expectedNonceHash, CancellationToken ct)
    {
        using var response = await http.PostAsync(
            "https://www.linkedin.com/oauth/v2/accessToken",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri,
                    ["client_id"] = options.Value.LinkedInClientId, ["client_secret"] = options.Value.LinkedInClientSecret
                }),
            ct);

        if (!response.IsSuccessStatusCode)
            throw new ApiException(401, "LinkedIn sign-in failed. Start again.");

        var tokens = await response.Content.ReadFromJsonAsync<LinkedInTokenResponse>(ct);

        if (string.IsNullOrWhiteSpace(tokens?.IdToken))
            throw new ApiException(401, "LinkedIn did not return an OpenID token. Enable Sign In with LinkedIn using OpenID Connect for the application.");

        return await identities.ValidateAsync(tokens.IdToken, expectedNonceHash, ct);
    }
    private sealed record LinkedInTokenResponse([property: JsonPropertyName("id_token")] string? IdToken);
}
