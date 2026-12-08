using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record GoodnessOfFitTestResult(
    int SampleSize,
    GoodnessOfFitDistribution Distribution,
    double SignificanceLevel,
    double ChiSquareStatistic,
    int? DegreesOfFreedom,
    double? CriticalValue,
    double? PValue,
    bool? RejectNullHypothesis,
    GoodnessOfFitValidity Validity,
    string Decision,
    string Method,
    IReadOnlyList<string> AssumptionsAndWarnings,
    IReadOnlyList<GoodnessOfFitBinResult> Bins);
