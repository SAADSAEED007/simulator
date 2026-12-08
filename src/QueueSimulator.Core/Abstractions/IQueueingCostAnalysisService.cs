using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

public interface IQueueingCostAnalysisService
{
    QueueCostOptimizationResult Optimize(QueueCostOptimizationRequest request);

    IReadOnlyList<QueueCostAlternativeResult> CompareAlternatives(
        IEnumerable<QueueCostAlternative> alternatives,
        QueueCostParameters costs);

    ObservedQueueCostResult CalculateObservedCost(
        SimulationStatistics statistics,
        int serverCount,
        QueueCostParameters costs);
}
