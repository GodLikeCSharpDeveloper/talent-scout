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
                var reason = FormatError(error);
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
                    status is 408 or 429 or >= 500 ? 503 : status == 404 ? 404 : 409,
                    $"Unipile rejected the operation (HTTP {status}). {reason}",
                    retryAt);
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
        catch (JsonException)
        {
            throw new ApiException(502, "Unipile returned an invalid response.");
        }
        catch (HttpRequestException)
        {
            throw new ApiException(503, "Unipile could not be reached.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(503, "Unipile request timed out.");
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

    private static string FormatError(UnipileErrorResponse? error)
    {
        var reason = string.Join(" ", new[] { error?.Type, error?.Title, error?.Detail }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());

        return reason.Length == 0 ? "Check account connection, permissions and provider limits." : string.Concat(reason.Take(800).Select(x => char.IsControl(x) ? ' ' : x));
    }
}