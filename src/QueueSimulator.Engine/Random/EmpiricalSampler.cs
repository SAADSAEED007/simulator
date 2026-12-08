using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

public sealed class EmpiricalSampler : IDistributionSampler
{
    private readonly double[] _observations;

    public EmpiricalSampler(IEnumerable<double> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);
        _observations = observations.ToArray();
        if (_observations.Length == 0 || _observations.Any(v => !double.IsFinite(v) || v <= 0))
        {
            throw new ArgumentException("Empirical observations must be non-empty, finite, and positive.", nameof(observations));
        }
    }

    public DistributionType DistributionType => DistributionType.Empirical;

    public DistributionMoments Moments
    {
        get
        {
            double mean = _observations.Average();
            double variance = _observations.Select(v => (v - mean) * (v - mean)).Average();
            return new(mean, variance);
        }
    }

    public double Sample(IRandomSource randomSource)
    {
        ArgumentNullException.ThrowIfNull(randomSource);
        int index = randomSource.NextInt(0, _observations.Length);
        return _observations[index];
    }
}
