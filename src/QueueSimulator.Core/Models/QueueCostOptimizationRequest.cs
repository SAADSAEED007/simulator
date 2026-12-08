namespace QueueSimulator.Core.Models;

/// <summary>A bounded server-count search over one queue and its selected theoretical model.</summary>
public sealed record QueueCostOptimizationRequest(
    SimulationConfiguration QueueConfiguration,
    IReadOnlyList<int> CandidateServerCounts,
    QueueCostParameters Costs);
