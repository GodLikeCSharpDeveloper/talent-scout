namespace TalentScout.Api.Features.Administration;

public sealed class AdministrationOptions
{
    private const string SubjectPrefix = "admin:";

    public string Login { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string PasswordHashFile { get; set; } = "";

    public bool Enabled => !string.IsNullOrWhiteSpace(Login);

    public string Subject => SubjectPrefix + Login.Trim();

    public string ResolvePasswordHash()
    {
        return string.IsNullOrWhiteSpace(PasswordHashFile) ? PasswordHash.Trim() : File.ReadAllText(PasswordHashFile).Trim();
    }
}