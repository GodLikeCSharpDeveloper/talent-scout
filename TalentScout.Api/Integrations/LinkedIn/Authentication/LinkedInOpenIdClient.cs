using System.Security.Claims;
using System.Text.Json.Serialization;
using Ardalis.Result;
using TalentScout.Api.Features.Authentication;

namespace TalentScout.Api.Integrations.LinkedIn.Authentication;

public sealed class LinkedInOpenIdClient(HttpClient http, IOptions<LinkedInAuthOptions> options, LinkedInIdentityValidator identities)
{
    public async Task<Result<ClaimsPrincipal>> AuthenticateAsync(string code, string redirectUri, CancellationToken ct)
    {
        using var response = await http.PostAsync(
            "https://www.linkedin.com/oauth/v2/accessToken",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri,
                    ["client_id"] = options.Value.ClientId, ["client_secret"] = options.Value.ClientSecret
                }),
            ct);

        if (!response.IsSuccessStatusCode)
            return Result<ClaimsPrincipal>.Error($"LinkedIn token exchange failed (HTTP {(int)response.StatusCode}). Start sign-in again.");

        var tokens = await response.Content.ReadFromJsonAsync<LinkedInTokenResponse>(ct);

        if (string.IsNullOrWhiteSpace(tokens?.IdToken))
            return Result<ClaimsPrincipal>.Error("LinkedIn did not return an OpenID token. Enable Sign In with LinkedIn using OpenID Connect for the application.");

        return await identities.ValidateAsync(tokens.IdToken, ct);
    }

    private sealed record LinkedInTokenResponse(
        [property: JsonPropertyName("id_token")]
        string? IdToken);
}