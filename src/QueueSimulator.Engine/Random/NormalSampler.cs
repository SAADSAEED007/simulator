using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

/// <summary>Normal distribution conditioned on a strictly positive duration.</summary>
public sealed class NormalSampler : IDistributionSampler
{
    private const int MaximumAttempts = 10_000;
    private readonly double _mean;
    private readonly double _standardDeviation;

    public NormalSampler(double mean, double standardDeviation)
    {
        RandomSampling.ValidatePositiveFinite(mean, nameof(mean));
        RandomSampling.ValidatePositiveFinite(standardDeviation, nameof(standardDeviation));
        _mean = mean;
        _standardDeviation = standardDeviation;
    }

    public DistributionType DistributionType => DistributionType.Normal;

    public DistributionMoments Moments
    {
        get
        {
            double alpha = -_mean / _standardDeviation;
            double survival = StandardNormalCdf(-alpha);
            double eta = StandardNormalPdf(alpha) / Math.Max(survival, double.Epsilon);
            double actualMean = _mean + _standardDeviation * eta;
            double actualVariance = _standardDeviation * _standardDeviation * (1 + alpha * eta - eta * eta);
            return new(actualMean, Math.Max(0, actualVariance));
        }
    }

    public double Sample(IRandomSource randomSource)
    {
        ArgumentNullException.ThrowIfNull(randomSource);
        for (int attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            double sample = _mean + _standardDeviation * RandomSampling.NextStandardNormal(randomSource);
            if (double.IsFinite(sample) && sample > 0)
            {
                return sample;
            }
        }

        throw new InvalidOperationException("Positive-truncated normal sampling exceeded its bounded retry limit.");
    }

    private static double StandardNormalPdf(double x) => Math.Exp(-0.5 * x * x) / Math.Sqrt(2 * Math.PI);

    private static double StandardNormalCdf(double x)
    {
        double sign = Math.Sign(x);
        double magnitude = Math.Abs(x) / Math.Sqrt(2);
        double t = 1 / (1 + 0.3275911 * magnitude);
        double erf = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-magnitude * magnitude);
        return 0.5 * (1 + sign * erf);
    }
}
