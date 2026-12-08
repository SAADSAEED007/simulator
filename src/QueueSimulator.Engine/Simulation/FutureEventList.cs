using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Events;

namespace QueueSimulator.Engine.Simulation;

/// <summary>
/// Sorted Future Event List (FEL) ordered deterministically by event time and sequence number.
/// </summary>
public sealed class FutureEventList : IFutureEventList
{
    private readonly SortedSet<SimulationEvent> _events = new();
    private readonly HashSet<long> _sequenceNumbers = [];

    public int Count => _events.Count;

    public bool IsEmpty => _events.Count == 0;

    public void Enqueue(SimulationEvent simulationEvent)
    {
        ArgumentNullException.ThrowIfNull(simulationEvent);

        if (!_sequenceNumbers.Add(simulationEvent.SequenceNumber))
        {
            throw new InvalidOperationException(
                $"Duplicate simulation event sequence {simulationEvent.SequenceNumber} detected within this run.");
        }

        _events.Add(simulationEvent);
    }

    public SimulationEvent DequeueNext()
    {
        if (_events.Count == 0)
        {
            throw new InvalidOperationException("Future Event List is empty.");
        }

        SimulationEvent next = _events.Min!;
        _events.Remove(next);
        return next;
    }

    public SimulationEvent? PeekNext() => _events.Count == 0 ? null : _events.Min;

    public bool RemoveWhere(Predicate<SimulationEvent> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        List<SimulationEvent> removed = _events.Where(e => predicate(e)).ToList();
        foreach (SimulationEvent simulationEvent in removed)
        {
            _events.Remove(simulationEvent);
        }

        return removed.Count > 0;
    }

    public IReadOnlyList<SimulationEvent> GetOrderedEvents() => _events.ToList();

    public void Clear()
    {
        _events.Clear();
        _sequenceNumbers.Clear();
    }
}

