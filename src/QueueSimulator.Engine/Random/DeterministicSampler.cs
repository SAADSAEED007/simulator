using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

/// <summary>
/// Returns a constant duration for deterministic (D) arrival or service processes.
/// </summary>
public sealed class DeterministicSampler : IDistributionSampler
{
    private readonly double _mean;

    public DeterministicSampler(double mean)
    {
        if (double.IsNaN(mean) || double.IsInfinity(mean) || mean <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mean), "Deterministic mean must be finite and greater than 0.");
        }

        _mean = mean;
    }

    public DistributionType DistributionType => DistributionType.Deterministic;

    public DistributionMoments Moments => new(_mean, 0);

    public double Sample(IRandomSource randomSource)
    {
        ArgumentNullException.ThrowIfNull(randomSource);
        return _mean;
    }
}

