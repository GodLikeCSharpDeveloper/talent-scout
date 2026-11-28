namespace TalentScout.Api.Infrastructure.Security;

public sealed class SecurityOptions
{
    public string ApiKey { get; set; } = "";
    public bool AllowLegacyApiKey { get; set; }
}