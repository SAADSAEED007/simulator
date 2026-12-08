using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Events;

/// <summary>
/// Immutable discrete event scheduled on the Future Event List (FEL).
/// Ordered deterministically by <see cref="ScheduledTime"/> ascending, then <see cref="SequenceNumber"/> ascending.
/// </summary>
public sealed class SimulationEvent : IComparable<SimulationEvent>
{
    public SimulationEvent(
        long sequenceNumber,
        double scheduledTime,
        SimulationEventType eventType,
        int? customerId = null,
        int? serverId = null,
        int priority = 0)
    {
        if (double.IsNaN(scheduledTime) || double.IsInfinity(scheduledTime) || scheduledTime < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scheduledTime), "ScheduledTime must be finite and non-negative.");
        }

        SequenceNumber = sequenceNumber;
        ScheduledTime = scheduledTime;
        EventType = eventType;
        CustomerId = customerId;
        ServerId = serverId;
        Priority = priority;
    }

    public long SequenceNumber { get; }

    public double ScheduledTime { get; }

    public SimulationEventType EventType { get; }

    public int? CustomerId { get; }

    public int? ServerId { get; }

    public int Priority { get; }

    /// <summary>
    /// Semantic precedence for events sharing a timestamp. Departures are processed
    /// before the horizon marker, and the horizon marker before arrivals.
    /// </summary>
    public int TypePrecedence => EventType switch
    {
        SimulationEventType.Departure => 0,
        SimulationEventType.SimulationEnd => 1,
        SimulationEventType.Arrival => 2,
        _ => int.MaxValue
    };

    public int CompareTo(SimulationEvent? other)
    {
        if (other is null)
        {
            return 1;
        }

        int timeComparison = ScheduledTime.CompareTo(other.ScheduledTime);
        if (timeComparison != 0)
        {
            return timeComparison;
        }

        int typeComparison = TypePrecedence.CompareTo(other.TypePrecedence);
        if (typeComparison != 0)
        {
            return typeComparison;
        }

        return SequenceNumber.CompareTo(other.SequenceNumber);
    }

    public override string ToString() =>
        $"[{ScheduledTime:F4}] {EventType} (Seq={SequenceNumber}, Customer={CustomerId?.ToString() ?? "-"}, Server={ServerId?.ToString() ?? "-"})";
}

