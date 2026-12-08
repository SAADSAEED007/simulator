namespace QueueSimulator.Core.Models;

/// <summary>
/// Preemptive-resume M/M/1 steady-state class results. MeanTotalWaitingTime includes
/// initial queue delay and any interrupted-service delay; no first-service response
/// time is inferred from mean turnaround.
/// </summary>
public sealed record PriorityClassAnalysisResult(
    int Priority,
    double ArrivalProbability,
    QueueingAnalysisMetric ArrivalRate,
    QueueingAnalysisMetric CumulativeLoadThroughClass,
    QueueingAnalysisMetric MeanTurnaroundTime,
    QueueingAnalysisMetric MeanTotalWaitingTime,
    QueueingAnalysisMetric MeanNumberInSystem,
    QueueingAnalysisMetric MeanNumberWaiting);
