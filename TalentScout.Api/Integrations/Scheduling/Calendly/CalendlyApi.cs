using System.Net.Http.Headers;
using System.Text.Json;

namespace TalentScout.Api.Integrations.Scheduling.Calendly;

public interface ICalendlyAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken ct);
}

public interface ICalendlyApi
{
    Task<CalendlyUser> GetCurrentUserAsync(string accessToken, CancellationToken ct);
    Task<CalendlyScheduledEvent> GetEventAsync(string eventUri, CancellationToken ct);
    Task EnsureWebhookAsync(string callback, string signingKey, CancellationToken ct);
}

public sealed class CalendlyApi(HttpClient http, ICalendlyAccessTokenProvider? session = null) : ICalendlyApi
{
    internal static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<CalendlyUser> GetCurrentUserAsync(string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(request, ct);
        await CheckAsync(response, ct);

        return (await response.Content.ReadFromJsonAsync<CalendlyResource<CalendlyUser>>(Json, ct))?.Resource
               ?? throw new ApiException(502, "Calendly returned an empty user.");
    }

    public async Task<CalendlyScheduledEvent> GetEventAsync(string eventUri, CancellationToken ct)
    {
        if (!Uri.TryCreate(eventUri, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "api.calendly.com" ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ApiException(400, "Invalid Calendly event reference.");

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != 2 || parts[0] != "scheduled_events")
            throw new ApiException(400, "Invalid Calendly event reference.");

        return (await GetAsync<CalendlyResource<CalendlyScheduledEvent>>($"scheduled_events/{Uri.EscapeDataString(parts[1])}", ct)).Resource;
    }

    public async Task EnsureWebhookAsync(string callback, string signingKey, CancellationToken ct)
    {
        var user = (await GetAsync<CalendlyResource<CalendlyUser>>("users/me", ct)).Resource;
        string? cursor = null;
        var seen = new HashSet<string>();
        do
        {
            var page = await GetAsync<CalendlyPage<CalendlySubscription>>(
                $"webhook_subscriptions?organization={Uri.EscapeDataString(user.CurrentOrganization)}&user={Uri.EscapeDataString(user.Uri)}&scope=user&count=100" +
                (cursor is null ? "" : "&page_token=" + Uri.EscapeDataString(cursor)),
                ct);

            if (page.Collection.Any(x => x.CallbackUrl == callback && x.State == "active" && x.Events.Contains("invitee.created")))
                return;

            cursor = page.Pagination?.NextPageToken;

            if (!string.IsNullOrEmpty(cursor) && !seen.Add(cursor))
                throw new ApiException(502, "Calendly repeated a subscription cursor.");
        } while (!string.IsNullOrEmpty(cursor));

        using var request = new HttpRequestMessage(HttpMethod.Post, "webhook_subscriptions")
        {
            Content = JsonContent.Create(
                new
                {
                    url = callback, events = new[] { "invitee.created" }, organization = user.CurrentOrganization,
                    user = user.Uri, scope = "user", signing_key = signingKey
                },
                options: Json)
        };
        await AuthenticateAsync(request, ct);
        using var response = await http.SendAsync(request, ct);
        await CheckAsync(response, ct);
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        await AuthenticateAsync(request, ct);
        using var response = await http.SendAsync(request, ct);
        await CheckAsync(response, ct);

        return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new ApiException(502, "Calendly returned an empty response.");
    }

    private async Task AuthenticateAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (session is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await session.GetAccessTokenAsync(ct));
    }

    private static async Task CheckAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            string? reason = null;
            try
            {
                var error = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                    reason = string.Concat((message.GetString() ?? "").Take(400).Select(c => char.IsControl(c) ? ' ' : c));
            }
            catch (JsonException)
            {
            }

            var operation = response.RequestMessage?.RequestUri?.AbsolutePath ?? "request";

            throw new ApiException(
                503,
                $"Calendly {operation} failed (HTTP {(int)response.StatusCode}). " +
                (reason ?? "Check the account plan and the OAuth application's granted permissions."));
        }
    }
}