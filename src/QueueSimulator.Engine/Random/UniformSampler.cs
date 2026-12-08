using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

public sealed class UniformSampler : IDistributionSampler
{
    private readonly double _minimum;
    private readonly double _maximum;

    public UniformSampler(double minimum, double maximum)
    {
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum < 0 || maximum <= minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum), "Uniform bounds must satisfy finite 0 <= minimum < maximum.");
        }

        _minimum = minimum;
        _maximum = maximum;
    }

    public DistributionType DistributionType => DistributionType.Uniform;

    public DistributionMoments Moments
    {
        get
        {
            double width = _maximum - _minimum;
            return new((_minimum + _maximum) / 2, width * width / 12);
        }
    }

    public double Sample(IRandomSource randomSource)
    {
        ArgumentNullException.ThrowIfNull(randomSource);
        double value = _minimum + (_maximum - _minimum) * RandomSampling.NextOpenUnit(randomSource);
        RandomSampling.ValidatePositiveFinite(value, nameof(value));
        return value;
    }
}
