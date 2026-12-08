using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

public sealed class ErlangSampler : IDistributionSampler
{
    private readonly GammaSampler _gamma;
    private readonly int _shape;
    private readonly double _rate;

    public ErlangSampler(int shape, double rate)
    {
        if (shape < 1 || shape > 1_000_000 || !double.IsFinite(rate) || rate <= 0 ||
            !double.IsFinite(shape / rate) || !double.IsFinite(shape / (rate * rate)))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), "Erlang shape must be a positive integer and rate must be finite and positive.");
        }

        _shape = shape;
        _rate = rate;
        _gamma = new GammaSampler(shape, 1.0 / rate);
    }

    public DistributionType DistributionType => DistributionType.Erlang;

    public DistributionMoments Moments => new(_shape / _rate, _shape / (_rate * _rate));

    public double Sample(IRandomSource randomSource) => _gamma.Sample(randomSource);
}
