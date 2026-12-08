using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>Transforms immutable DES snapshots and event traces into chart data.</summary>
public interface ISimulationVisualizationDataService
{
    SimulationVisualizationData Create(
        SimulationStatistics statistics,
        IReadOnlyList<SimulationTraceRecord> trace,
        SimulationConfiguration? configuration);
}
