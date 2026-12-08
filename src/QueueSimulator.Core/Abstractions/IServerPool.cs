using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Manages one or more parallel service channels.
/// </summary>
public interface IServerPool
{
    int Capacity { get; }

    int BusyCount { get; }

    int IdleCount { get; }

    IReadOnlyList<Server> Servers { get; }

    Server? TryGetIdleServer();

    Server? TryGetPreemptableServer(int incomingPriority);

    Server GetById(int serverId);

    void Reset(int serverCount);
}

