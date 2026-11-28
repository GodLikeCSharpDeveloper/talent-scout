namespace TalentScout.Data.Persistence;
public sealed class WorkspaceScope
{
    public static readonly Guid LegacyOwner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public bool IsSystem { get; private set; } = true;
    public Guid? UserId { get; private set; }
    public Guid? SessionId { get; private set; }

    public void Public()
    {
        IsSystem = false;
        UserId = null;
        SessionId = null;
    }

    public void System()
    {
        IsSystem = true;
        UserId = null;
        SessionId = null;
    }

    public void ForUser(Guid userId, Guid? sessionId = null)
    {
        IsSystem = false;
        UserId = userId;
        SessionId = sessionId;
    }

    public void CopyFrom(WorkspaceScope other)
    {
        IsSystem = other.IsSystem;
        UserId = other.UserId;
        SessionId = other.SessionId;
    }
}

public interface IWorkspaceOwned
{
    Guid OwnerId { get; set; }
}