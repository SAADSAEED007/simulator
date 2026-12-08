namespace QueueSimulator.Core.Models;

/// <summary>Immutable presentation-ready data derived from one simulation snapshot.</summary>
public sealed record SimulationVisualizationData(
    IReadOnlyList<GanttLaneData> GanttLanes,
    IReadOnlyList<CustomerMetricPoint> WaitingTime,
    IReadOnlyList<ArrivalMetricPoint> Arrivals,
    IReadOnlyList<CustomerMetricPoint> TurnaroundTime,
    IReadOnlyList<QueueLengthInterval> QueueLength,
    IReadOnlyList<PriorityMetricPoint> AverageWaitingByPriority,
    IReadOnlyList<PriorityMetricPoint> AverageTurnaroundByPriority,
    bool PriorityGraphsApplicable,
    int CompletedCustomerCount,
    double ObservationHorizon,
    double QueueArea);

public sealed record GanttLaneData(int ServerId, IReadOnlyList<GanttIntervalData> Intervals);

public sealed record GanttIntervalData(
    int ServerId,
    int? CustomerId,
    double StartTime,
    double EndTime,
    int? Priority,
    bool IsIdle,
    bool WasPreempted,
    bool WasTruncated)
{
    public double Duration => Math.Max(0, EndTime - StartTime);
}

public sealed record CustomerMetricPoint(
    int CustomerId,
    double ArrivalTime,
    double? Value,
    bool IsCompleted);

public sealed record ArrivalMetricPoint(
    int CustomerId,
    double ArrivalTime,
    double? InterarrivalTime);

public sealed record QueueLengthInterval(double StartTime, double EndTime, int QueueLength)
{
    public double Duration => Math.Max(0, EndTime - StartTime);
}

public sealed record PriorityMetricPoint(int Priority, int CompletedCustomers, double? AverageValue);
