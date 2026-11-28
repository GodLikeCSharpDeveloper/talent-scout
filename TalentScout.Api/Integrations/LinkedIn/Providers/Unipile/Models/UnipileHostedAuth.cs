using System.Text.Json.Serialization;

namespace TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;

public sealed record UnipileHostedAuthRequest(
    string Type,
    string[] Providers,
    string ApiUrl,
    [property: JsonPropertyName("expiresOn")]
    string ExpiresOn,
    string Name,
    string NotifyUrl,
    string SuccessRedirectUrl,
    string FailureRedirectUrl,
    string? ReconnectAccount);

public sealed record UnipileHostedAuthUrl(string Url);