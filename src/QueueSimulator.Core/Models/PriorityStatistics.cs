namespace QueueSimulator.Core.Models;

/// <summary>
/// Immutable counts for all admitted customers in one priority class. Average times
/// describe completed customers only and are null when the class has no completions.
/// </summary>
public sealed record PriorityStatistics(
    int Priority,
    int AdmittedCustomers,
    int CompletedCustomers,
    int UnfinishedCustomers,
    double? AverageWaitingTime,
    double? AverageResponseTime,
    double? AverageTurnaroundTime,
    double? AverageRequiredServiceDuration,
    int TotalPreemptions);
