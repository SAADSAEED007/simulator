namespace QueueSimulator.Core.Models;

/// <summary>Continuous intervals are [lower, upper), with null denoting an infinite tail.</summary>
public sealed record GoodnessOfFitBinSpec(
    string Label,
    double? LowerBound,
    double? UpperBound,
    int? DiscreteValue = null,
    bool IsUpperTail = false,
    double? SuppliedProbability = null);
