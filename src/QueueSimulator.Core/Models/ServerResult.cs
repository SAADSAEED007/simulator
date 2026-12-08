namespace QueueSimulator.Core.Models;

/// <summary>Immutable observed statistics for one configured server.</summary>
public sealed record ServerResult(
    int ServerId,
    int CompletedCustomers,
    double BusyTime,
    double IdleTime,
    double Utilization,
    IReadOnlyList<GanttSegment> ServiceSegments,
    bool IsBusyAtObservationEnd);
