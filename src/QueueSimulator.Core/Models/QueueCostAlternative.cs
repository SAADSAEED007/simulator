namespace QueueSimulator.Core.Models;

/// <summary>A named equipment/service configuration. A supplied total operating rate overrides per-server costing.</summary>
public sealed record QueueCostAlternative(
    string Name,
    SimulationConfiguration Configuration,
    double OperatingCostPerServerPerTimeUnit,
    double? TotalOperatingCostPerTimeUnit = null);
