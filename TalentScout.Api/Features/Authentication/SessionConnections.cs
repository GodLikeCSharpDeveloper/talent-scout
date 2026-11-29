using System.Collections.Concurrent;

namespace TalentScout.Api.Features.Authentication;

public sealed class SessionConnections
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, Action>> connections = new();

    public void Add(Guid session, string connection, Action abort)
    {
        connections.GetOrAdd(session, _ => new ConcurrentDictionary<string, Action>())[connection] = abort;
    }

    public void Remove(Guid session, string connection)
    {
        if (connections.TryGetValue(session, out var items))
            items.TryRemove(connection, out _);
    }

    public void Revoke(Guid session)
    {
        if (connections.TryRemove(session, out var items))
        {
            foreach (var abort in items.Values)
                abort();
        }
    }
}