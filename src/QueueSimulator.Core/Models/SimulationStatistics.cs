namespace QueueSimulator.Core.Models;

/// <summary>
/// Aggregated performance metrics computed from actual simulated events.
/// </summary>
public sealed class SimulationStatistics
{
    public int TotalArrivals { get; init; }

    public int CompletedCustomers { get; init; }

    public int PreemptionCount { get; init; }

    public double TotalSimulationTime { get; init; }

    /// <summary>Mean total waiting time over completed customers only.</summary>
    public double AverageWaitingTime { get; init; }

    /// <summary>Mean turnaround over completed customers only.</summary>
    public double AverageTurnaroundTime { get; init; }

    /// <summary>Mean first-service response time over customers that started service and completed.</summary>
    public double AverageResponseTime { get; init; }

    /// <summary>Mean original service requirement among all admitted customers, including unfinished customers.</summary>
    public double AverageRequiredServiceDuration { get; init; }

    public double AverageInterarrivalTime { get; init; }

    /// <summary>Queue-area divided by observation duration [0, TotalSimulationTime].</summary>
    public double TimeWeightedAverageQueueLength { get; init; }

    /// <summary>System-area divided by observation duration [0, TotalSimulationTime].</summary>
    public double TimeWeightedAverageNumberInSystem { get; init; }

    public int MaxObservedQueueLength { get; init; }

    public double ObservedBusyTime { get; init; }

    public double ObservedIdleTime { get; init; }

    public double OverallCapacityUtilization { get; init; }

    public double MeanBusyServers { get; init; }

    /// <summary>Fraction of the observation interval during which every configured server is busy.</summary>
    public double ProbabilityAllServersBusy { get; init; }

    /// <summary>Fraction of the observation interval during which the system population is zero.</summary>
    public double ProbabilitySystemEmpty { get; init; }

    public IReadOnlyList<ServerResult> ServerResults { get; init; } = [];

    /// <summary>Fraction that waited before their first service start; excludes interruptions after service began.</summary>
    public double ProbabilityAnArrivalWaited { get; init; }

    /// <summary>Fraction of admitted customers with positive total waiting, including post-preemption delays.</summary>
    public double ProbabilityCustomerExperiencedAnyWaiting { get; init; }

    public double Throughput { get; init; }

    public IReadOnlyDictionary<int, double> ServerUtilizations { get; init; } = new Dictionary<int, double>();

    public IReadOnlyList<GanttSegment> GanttSegments { get; init; } = [];

    public IReadOnlyList<CustomerResult> CustomerResults { get; init; } = [];

    public IReadOnlyList<PriorityStatistics> PriorityStatistics { get; init; } = [];
}

