using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record AnalysisMetricComparison(
    string MetricName,
    double? ActualValue,
    double? ReferenceValue,
    double? SignedDifference,
    double? AbsoluteDifference,
    double? AbsolutePercentageError,
    AnalysisValueStatus ReferenceStatus,
    string ObservationDefinition,
    string? Limitation);
