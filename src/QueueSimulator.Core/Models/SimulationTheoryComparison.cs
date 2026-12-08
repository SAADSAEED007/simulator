using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record SimulationTheoryComparison(
    QueueingModelType ModelType,
    SchedulingDiscipline Discipline,
    IReadOnlyList<AnalysisMetricComparison> Metrics);
