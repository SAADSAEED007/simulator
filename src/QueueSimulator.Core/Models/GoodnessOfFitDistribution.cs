using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>Parameters are expressed in the observation's duration unit, except PoissonMean.</summary>
public sealed record GoodnessOfFitDistribution(
    GoodnessOfFitDistributionType Type,
    double Rate = 1,
    double Mean = 1,
    double StandardDeviation = 1,
    double Minimum = 0,
    double Maximum = 1,
    double Shape = 1,
    double Scale = 1,
    int ErlangShape = 1,
    double PoissonMean = 1,
    IReadOnlyList<double>? CategoryProbabilities = null);
