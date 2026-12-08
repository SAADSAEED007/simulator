namespace QueueSimulator.Core.Models;

public sealed record QueueCostOptimizationResult(
    QueueCostParameters Costs,
    IReadOnlyList<QueueCostCandidateResult> Candidates,
    double? MinimumCostRate,
    IReadOnlyList<int> MinimumCostServerCounts,
    string SearchScope,
    string Summary);
