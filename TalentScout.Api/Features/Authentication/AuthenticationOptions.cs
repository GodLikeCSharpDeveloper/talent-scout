namespace TalentScout.Api.Features.Authentication;

public sealed class AuthenticationOptions
{
    public string LinkedInClientId { get; set; } = "";
    public string LinkedInClientSecret { get; set; } = "";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(LinkedInClientId) && !string.IsNullOrWhiteSpace(LinkedInClientSecret);
}