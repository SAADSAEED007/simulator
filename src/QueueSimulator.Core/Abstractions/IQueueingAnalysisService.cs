using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>Calculates steady-state queueing theory directly from a validated configuration.</summary>
public interface IQueueingAnalysisService
{
    QueueingAnalysisResult Analyze(SimulationConfiguration configuration);

    SimulationTheoryComparison Compare(
        SimulationStatistics simulation,
        QueueingAnalysisResult analysis,
        string? observationDefinition = null);
}
