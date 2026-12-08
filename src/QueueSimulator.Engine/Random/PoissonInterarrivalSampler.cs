using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

/// <summary>
/// Inverse-CDF sampler for a discrete Poisson count multiplied by a fixed time step.
/// </summary>
public sealed class PoissonInterarrivalSampler : IDistributionSampler
{
    public const double MaximumLambda = DistributionConfiguration.MaximumPoissonLambda;

    private readonly double _lambda;
    private readonly double _timeStep;
    private readonly int _maximumSupport;

    public PoissonInterarrivalSampler(double lambda, double timeStep = 1.0)
    {
        if (!double.IsFinite(lambda) || lambda <= 0 || lambda > MaximumLambda)
        {
            throw new ArgumentOutOfRangeException(nameof(lambda),
                $"Lambda must be finite, greater than zero, and no greater than {MaximumLambda:G}.");
        }
        if (!double.IsFinite(timeStep) || timeStep <= 0 ||
            !double.IsFinite(lambda * timeStep) || lambda * timeStep <= 0 ||
            !double.IsFinite(lambda * timeStep * timeStep) || lambda * timeStep * timeStep <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeStep), "Time step and effective moments must be finite and positive.");
        }

        _lambda = lambda;
        _timeStep = timeStep;
        _maximumSupport = (int)Math.Ceiling(lambda + 16 * Math.Sqrt(lambda) + 128);
        Moments = new DistributionMoments(lambda * timeStep, lambda * timeStep * timeStep);
    }

    public DistributionType DistributionType => DistributionType.Poisson;

    public DistributionMoments Moments { get; }

    public double Sample(IRandomSource randomSource)
    {
        ArgumentNullException.ThrowIfNull(randomSource);
        double draw = RandomSampling.NextUnit(randomSource);
        double probability = Math.Exp(-_lambda);
        double cumulative = 0;
        double compensation = 0;

        for (int k = 0; k <= _maximumSupport; k++)
        {
            // Kahan summation keeps the inverse-CDF comparison stable in the tail.
            double adjustedProbability = probability - compensation;
            double nextCumulative = cumulative + adjustedProbability;
            compensation = (nextCumulative - cumulative) - adjustedProbability;
            cumulative = nextCumulative;

            if (draw <= cumulative || k == _maximumSupport)
            {
                double sample = k * _timeStep;
                if (!double.IsFinite(sample))
                    throw new InvalidOperationException("The sampled Poisson interval is outside the finite time range.");
                return sample;
            }

            // Recurrence avoids factorials: p(k+1) = p(k) * lambda / (k+1).
            probability *= _lambda / (k + 1.0);
        }

        throw new InvalidOperationException("Poisson inverse-CDF sampling exceeded its supported iteration bound.");
    }
}
