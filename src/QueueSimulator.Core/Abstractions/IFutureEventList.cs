using QueueSimulator.Core.Events;

namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Priority-ordered Future Event List (FEL). Events are ordered by timestamp,
/// semantic type precedence, then unique sequence number.
/// </summary>
public interface IFutureEventList
{
    int Count { get; }

    bool IsEmpty { get; }

    void Enqueue(SimulationEvent simulationEvent);

    SimulationEvent DequeueNext();

    SimulationEvent? PeekNext();

    bool RemoveWhere(Predicate<SimulationEvent> predicate);

    IReadOnlyList<SimulationEvent> GetOrderedEvents();

    void Clear();
}

