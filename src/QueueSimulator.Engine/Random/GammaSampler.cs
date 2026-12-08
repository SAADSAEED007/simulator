using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

public sealed class GammaSampler : IDistributionSampler
{
    private const int MaximumAttempts = 10_000;
    private readonly double _shape;
    private readonly double _scale;

    public GammaSampler(double shape, double scale)
    {
        RandomSampling.ValidatePositiveFinite(shape, nameof(shape));
        RandomSampling.ValidatePositiveFinite(scale, nameof(scale));
        double mean = shape * scale;
        double variance = shape * scale * scale;
        if (!double.IsFinite(mean) || !double.IsFinite(variance))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), "Gamma moments must be finite.");
        }
        _shape = shape;
        _scale = scale;
    }

    public DistributionType DistributionType => DistributionType.Gamma;

    public DistributionMoments Moments => new(_shape * _scale, _shape * _scale * _scale);

    public double Sample(IRandomSource randomSource)
    {
        ArgumentNullException.ThrowIfNull(randomSource);
        double sample = _shape < 1
            ? SampleShapeAtLeastOne(randomSource, _shape + 1) * Math.Pow(RandomSampling.NextOpenUnit(randomSource), 1.0 / _shape)
            : SampleShapeAtLeastOne(randomSource, _shape);
        sample *= _scale;
        RandomSampling.ValidatePositiveFinite(sample, nameof(sample));
        return sample;
    }

    private static double SampleShapeAtLeastOne(IRandomSource randomSource, double shape)
    {
        double d = shape - 1.0 / 3.0;
        double c = 1.0 / Math.Sqrt(9.0 * d);
        for (int attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            double x = RandomSampling.NextStandardNormal(randomSource);
            double v = 1 + c * x;
            if (v <= 0)
            {
                continue;
            }

            v *= v * v;
            double u = RandomSampling.NextOpenUnit(randomSource);
            if (u < 1 - 0.0331 * x * x * x * x || Math.Log(u) < 0.5 * x * x + d * (1 - v + Math.Log(v)))
            {
                return d * v;
            }
        }

        throw new InvalidOperationException("Gamma sampling exceeded its bounded rejection limit.");
    }
}
