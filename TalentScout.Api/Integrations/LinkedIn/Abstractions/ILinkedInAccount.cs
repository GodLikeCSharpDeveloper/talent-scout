namespace TalentScout.Api.Integrations.LinkedIn.Abstractions;

public interface ILinkedInAccount
{
    Task<string> GetIdAsync(CancellationToken ct);
}