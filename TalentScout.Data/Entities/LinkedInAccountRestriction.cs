namespace TalentScout.Data.Entities;

public enum LinkedInRestrictionScope
{
    Invitations,
    Messages,
    Requests,
    Account
}

public sealed class LinkedInAccountRestriction
{
    public string AccountId { get; set; } = "";
    public LinkedInRestrictionScope Scope { get; set; }
    public string Code { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset ObservedAt { get; set; }
    public DateTimeOffset? RetryAt { get; set; }
}