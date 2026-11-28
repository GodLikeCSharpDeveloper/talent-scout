namespace TalentScout.Data.Entities;
public sealed class SignInAttempt
{
    public string StateHash { get; set; } = "";
    public string NonceHash { get; set; } = "";
    public string ProofChallenge { get; set; } = "";
    public string ReturnUrl { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? CallbackUsedAt { get; set; }
    public Guid? UserId { get; set; }
    public string? CompletionCodeHash { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? ExchangedAt { get; set; }
}