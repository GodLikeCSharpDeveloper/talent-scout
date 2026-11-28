using TalentScout.Api.Integrations.LinkedIn.Models;

namespace TalentScout.Api.Integrations.LinkedIn.Abstractions;

public sealed record LinkedInLogin(string State, DateTimeOffset ExpiresAt, string NotifyUrl, string SuccessUrl, string FailureUrl, string? ReconnectAccountId);

public interface ILinkedInAccountAuthentication
{
    Task<string> GetLoginUrlAsync(LinkedInLogin login, CancellationToken ct);
    Task<LinkedInAccount> GetAccountAsync(string id, CancellationToken ct);
}