using System.Net.Http.Headers;
using System.Text;
using TalentScout.Api.Infrastructure.Http;

namespace TalentScout.Api.Integrations.Scheduling.Calendly;

public sealed record CalendlyTokens(string AccessToken, string RefreshToken, int ExpiresIn);

public sealed class CalendlyOAuthApi(HttpClient http, IOptions<CalendlyOptions> options, IOptions<PublicApiOptions> publicApi)
{
    public Task<CalendlyTokens> ExchangeAsync(string code, string verifier, CancellationToken ct)
    {
        return TokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code", ["code"] = code, ["code_verifier"] = verifier,
                ["redirect_uri"] = publicApi.Value.Callback("calendly"), ["client_id"] = options.Value.ClientId
            },
            ct);
    }

    public Task<CalendlyTokens> RefreshAsync(string token, CancellationToken ct)
    {
        return TokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token", ["refresh_token"] = token, ["client_id"] = options.Value.ClientId
            },
            ct);
    }

    private async Task<CalendlyTokens> TokenAsync(Dictionary<string, string> fields, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "oauth/token") { Content = new FormUrlEncodedContent(fields) };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(
                Encoding.UTF8.GetBytes(
                    options.Value.ClientId + ":" + options.Value.ClientSecret)));
        using var response = await http.SendAsync(request, ct);

        if (!response.IsSuccessStatusCode)
            throw new ApiException(503, "Calendly authorization failed. Connect the account again.");

        var tokens = await response.Content.ReadFromJsonAsync<CalendlyTokens>(CalendlyApi.Json, ct);

        if (tokens is null || string.IsNullOrWhiteSpace(tokens.AccessToken) || string.IsNullOrWhiteSpace(tokens.RefreshToken) || tokens.ExpiresIn <= 0)
            throw new ApiException(502, "Calendly returned invalid authorization data.");

        return tokens;
    }
}