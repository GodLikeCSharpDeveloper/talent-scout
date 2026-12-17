namespace TalentScout.Data.Entities;

public sealed class ApplicationUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string LinkedInSubject { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public bool IsAdmin { get; set; }
    public DateTimeOffset? DisabledAt { get; set; }
    public string? DisabledReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}