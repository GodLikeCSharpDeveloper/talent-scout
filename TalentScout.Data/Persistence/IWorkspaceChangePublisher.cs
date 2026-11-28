namespace TalentScout.Data.Persistence;

public interface IWorkspaceChangePublisher
{
    Task ChangedAsync(string[] entities, IEnumerable<Guid> owners);
}
