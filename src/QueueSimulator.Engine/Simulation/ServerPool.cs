using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Simulation;

/// <summary>
/// Manages the pool of parallel servers in single-server or multi-server configurations.
/// </summary>
public sealed class ServerPool : IServerPool
{
    private readonly List<Server> _servers = [];

    public int Capacity => _servers.Count;

    public int BusyCount => _servers.Count(s => !s.IsIdle);

    public int IdleCount => _servers.Count(s => s.IsIdle);

    public IReadOnlyList<Server> Servers => _servers;

    public void Reset(int serverCount)
    {
        if (serverCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(serverCount), "ServerCount must be at least 1.");
        }

        _servers.Clear();
        for (int i = 1; i <= serverCount; i++)
        {
            _servers.Add(new Server(i));
        }
    }

    public Server? TryGetIdleServer() => _servers.FirstOrDefault(s => s.IsIdle);

    public Server? TryGetPreemptableServer(int incomingPriority)
    {
        // Lower numeric priority value = higher priority.
        // Select the busy server running the lowest-priority (highest numeric value) customer.
        return _servers
            .Where(s => !s.IsIdle && s.CurrentCustomer is not null && s.CurrentCustomer.Priority > incomingPriority)
            .OrderByDescending(s => s.CurrentCustomer!.Priority)
            .ThenByDescending(s => s.CurrentServiceStartTime ?? 0)
            // If victim class and start time tie, choose the lowest server ID deterministically.
            .ThenBy(s => s.Id)
            .FirstOrDefault();
    }

    public Server GetById(int serverId)
    {
        Server? server = _servers.FirstOrDefault(s => s.Id == serverId);
        return server ?? throw new KeyNotFoundException($"Server with ID {serverId} was not found.");
    }
}

