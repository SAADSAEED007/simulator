using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.ViewModels;

public sealed record TheoryComparisonRow(
    string MetricName,
    string SimulatedValue,
    string ReferenceValue,
    string Classification,
    string SignedDifference,
    string AbsoluteDifference,
    string PercentageError,
    string ObservationOrCohort,
    string Limitation);

public sealed record AnalysisAssumptionRow(string Assumption);
