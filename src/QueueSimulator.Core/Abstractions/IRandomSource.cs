namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Deterministic pseudo-random number source for reproducible simulations.
/// </summary>
public interface IRandomSource
{
    double NextDouble();

    int NextInt(int minValue, int maxValue);
}

