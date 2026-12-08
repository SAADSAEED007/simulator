namespace QueueSimulator.Core.Models;

/// <summary>
/// Represents a contiguous service interval on a server for Gantt chart visualization.
/// </summary>
public sealed record GanttSegment(
    int ServerId,
    int CustomerId,
    double StartTime,
    double EndTime,
    int Priority,
    bool WasPreempted,
    bool WasTruncated = false)
{
    public double Duration => Math.Max(0, EndTime - StartTime);
}

