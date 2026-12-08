using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record KolmogorovSmirnovTestResult(
    int SampleSize,
    GoodnessOfFitDistribution Distribution,
    double SignificanceLevel,
    double DPlus,
    double DMinus,
    double Statistic,
    double? CriticalValue,
    double? PValue,
    double? MonteCarloStandardError,
    bool? RejectNullHypothesis,
    bool ContainsTies,
    GoodnessOfFitValidity Validity,
    string Decision,
    string Method,
    int? BootstrapReplications,
    IReadOnlyList<string> AssumptionsAndWarnings,
    IReadOnlyList<KolmogorovSmirnovPointResult> Points);
