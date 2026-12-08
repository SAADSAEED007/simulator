using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record QueueCostCandidateResult(
    int ServerCount,
    double? OfferedTrafficIntensity,
    QueueStabilityStatus Stability,
    double? MeanWaitingTime,
    double? MeanTimeInSystem,
    double? MeanQueueLength,
    double? MeanNumberInSystem,
    double OperatingCostRate,
    double? CustomerDelayCostRate,
    double? TotalCostRate,
    AnalysisValueStatus Classification,
    bool IsOptimizationEligible,
    string MethodName,
    IReadOnlyList<string> Warnings);
