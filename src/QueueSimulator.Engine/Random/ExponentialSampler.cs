using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

/// <summary>
/// Samples exponentially distributed durations via inverse transform sampling.
/// </summary>
public sealed class ExponentialSampler : IDistributionSampler
{
    private readonly double _rate;

    public ExponentialSampler(double rate)
    {
        if (double.IsNaN(rate) || double.IsInfinity(rate) || rate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), "Exponential rate must be finite and greater than 0.");
        }

        _rate = rate;
    }

    public DistributionType DistributionType => DistributionType.Exponential;

    public DistributionMoments Moments => new(1.0 / _rate, 1.0 / (_rate * _rate));

    public double Sample(IRandomSource randomSource)
    {
        ArgumentNullException.ThrowIfNull(randomSource);

        double u = RandomSampling.NextOpenUnit(randomSource);
        double sample = -Math.Log(u) / _rate;
        RandomSampling.ValidatePositiveFinite(sample, nameof(sample));
        return sample;
    }
}

