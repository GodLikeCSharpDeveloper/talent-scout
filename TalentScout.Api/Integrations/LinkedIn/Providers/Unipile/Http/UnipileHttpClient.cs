using System.Text.Json;
using System.Text.Json.Serialization;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;

public sealed class UnipileHttpClient(HttpClient http, ILinkedInAccountHealth? health = null) : IUnipileHttpClient
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        return SendAsync<T>(HttpMethod.Get, path, null, ct);
    }

    public Task<T> PostAsync<T>(string path, object body, CancellationToken ct)
    {
        return SendAsync<T>(HttpMethod.Post, path, JsonContent.Create(body, options: JsonOptions), ct);
    }

    public async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        if (http.BaseAddress is null)
            throw new ApiException(503, "Unipile is not configured.");

        var operation = method == HttpMethod.Post && path == "users/invite" ? LinkedInRestrictionScope.Invitations :
            method == HttpMethod.Post && path.StartsWith("chats", StringComparison.Ordinal) ? LinkedInRestrictionScope.Messages : LinkedInRestrictionScope.Requests;
        var administration = path.StartsWith("webhooks", StringComparison.Ordinal) || path.StartsWith("accounts", StringComparison.Ordinal) || path.StartsWith("hosted/", StringComparison.Ordinal);
        if (health is not null && !administration)
            await health.GuardAsync(operation, ct);

        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Accept.ParseAdd("application/json");
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                var error = await ReadErrorAsync(response.Content, ct);
                var diagnostics = FormatError(error);
                var reason = PublicError(status, error?.Type, administration);
                var limited = status == 429 || error?.Type == "errors/cannot_resend_yet";
                DateTimeOffset? retryAt = null;
                if (health is not null && !administration && (limited || status == 401))
                {
                    retryAt = response.Headers.RetryAfter?.Date ?? DateTimeOffset.UtcNow.Add(
                        response.Headers.RetryAfter?.Delta ??
                        (error?.Type == "errors/cannot_resend_yet" ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(5)));
                    var category = status == 401 ? LinkedInRestrictionScope.Account :
                        error?.Type == "errors/cannot_resend_yet" ? LinkedInRestrictionScope.Invitations : LinkedInRestrictionScope.Requests;
                    await health.BlockAsync(category, error?.Type ?? $"HTTP_{status}", reason, retryAt, ct);
                }

                throw new ApiException(
                    status is 408 or 429 or >= 500 ? 503 : status == 404 ? 404 : status == 400 && administration ? 502 : 409,
                    reason,
                    retryAt,
                    diagnosticDetails: $"Unipile HTTP {status}; operation {method} {path.Split('?')[0]}; {diagnostics}");
            }

            if (health is not null && !administration)
            {
                if (operation is LinkedInRestrictionScope.Invitations or LinkedInRestrictionScope.Messages)
                    await health.ClearAsync(operation, ct);
                if (method == HttpMethod.Get && path.StartsWith("users/", StringComparison.Ordinal) && !path.StartsWith("users/invite", StringComparison.Ordinal))
                    await health.ClearAsync(LinkedInRestrictionScope.Account, ct);
                await health.ClearAsync(LinkedInRestrictionScope.Requests, ct);
            }

            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct)
                   ?? throw new ApiException(502, "Unipile returned an empty response.");
        }
        catch (JsonException exception)
        {
            throw new ApiException(502, "Unipile returned an invalid response.", innerException: exception);
        }
        catch (HttpRequestException exception)
        {
            throw new ApiException(503, "Unipile could not be reached.", innerException: exception);
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(503, "Unipile request timed out.", innerException: exception);
        }
    }

    private static async Task<UnipileErrorResponse?> ReadErrorAsync(HttpContent content, CancellationToken ct)
    {
        try
        {
            return await content.ReadFromJsonAsync<UnipileErrorResponse>(JsonOptions, ct);
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string PublicError(int status, string? type, bool administration)
    {
        if (type is "errors/cannot_resend_yet" or "errors/cannot_resend")
            return "LinkedIn does not allow resending this invitation yet. Try again later.";

        return status switch
        {
            401 when !administration => "LinkedIn connection expired. Reconnect the account in settings.",
            401 or 403 when administration => "LinkedIn integration is unavailable. Check the server configuration.",
            403 => "LinkedIn does not allow this action for the connected account.",
            404 => "The LinkedIn resource was not found.",
            408 or >= 500 => "LinkedIn is temporarily unavailable. Try again later.",
            429 => "LinkedIn request limit reached. Try again later.",
            _ when administration => "Could not connect LinkedIn. Check the server configuration or try again.",
            _ => "LinkedIn could not complete this action. Check the account status and try again."
        };
    }

    private static string FormatError(UnipileErrorResponse? error)
    {
        var reason = string.Join(" ", new[] { error?.Type, error?.Title, error?.Detail }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());

        return reason.Length == 0 ? "Check account connection, permissions and provider limits." : string.Concat(reason.Take(2000).Select(x => char.IsControl(x) ? ' ' : x));
    }
}