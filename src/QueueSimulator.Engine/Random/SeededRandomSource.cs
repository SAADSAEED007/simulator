using QueueSimulator.Core.Abstractions;

namespace QueueSimulator.Engine.Random;

/// <summary>
/// Deterministic random number generator wrapping <see cref="System.Random"/> with an explicit seed.
/// </summary>
public sealed class SeededRandomSource : IRandomSource
{
    private readonly System.Random _random;

    public SeededRandomSource(int seed)
    {
        Seed = seed;
        _random = new System.Random(seed);
    }

    public int Seed { get; }

    public double NextDouble() => _random.NextDouble();

    public int NextInt(int minValue, int maxValue)
    {
        if (minValue >= maxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(maxValue), "maxValue must be greater than minValue.");
        }

        return _random.Next(minValue, maxValue);
    }
}

