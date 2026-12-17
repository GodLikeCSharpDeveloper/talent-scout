namespace TalentScout.Api.Tests.Infrastructure;

public static class TestConstants
{
    public const string AdminLogin = "Admin";
    public const string AdminPassword = "correct horse battery staple";
    public static readonly string AdminPasswordHash = TalentScout.Api.Features.Administration.AdminPasswordHasher.Hash(AdminPassword);
    public const string WebhookSecret = "test-webhook-secret-32-characters-only";
    public const string CalendlySigningKey = "calendly-tests-signing-key-32-characters";
    public const string ExtensionOrigin = "https://aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.chromiumapp.org";
    public const string ConnectionsReturnUrl = ExtensionOrigin + "/connections-complete";
    public const string SignInReturnUrl = ExtensionOrigin + "/signin-complete";
    public const string PublicApiUrl = "https://api.talentscout.invalid";
    public const string LinkedInAccountId = "test-account";
    public const string CalendlyUserUri = "https://api.calendly.com/users/test";
}