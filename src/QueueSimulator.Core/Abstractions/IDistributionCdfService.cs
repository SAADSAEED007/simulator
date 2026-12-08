using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>Shared CDF and probability-mass calculations for goodness-of-fit and future distribution analysis.</summary>
public interface IDistributionCdfService
{
    double CumulativeProbability(GoodnessOfFitDistribution distribution, double value);
    double ProbabilityMass(GoodnessOfFitDistribution distribution, int value);
    double IntervalProbability(GoodnessOfFitDistribution distribution, GoodnessOfFitBinSpec bin);
}
