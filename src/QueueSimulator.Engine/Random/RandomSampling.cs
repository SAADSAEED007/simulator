using QueueSimulator.Core.Abstractions;

namespace QueueSimulator.Engine.Random;

internal static class RandomSampling
{
    public static double NextUnit(IRandomSource randomSource)
    {
        double value = randomSource.NextDouble();
        if (!double.IsFinite(value) || value < 0 || value >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(randomSource), "Random variates must be finite and in [0, 1).");
        }

        return value;
    }

    public static double NextOpenUnit(IRandomSource randomSource)
    {
        double value = NextUnit(randomSource);
        return value == 0 ? Math.BitIncrement(0.0) : value;
    }

    public static double NextStandardNormal(IRandomSource randomSource)
    {
        double u1 = NextOpenUnit(randomSource);
        double u2 = NextUnit(randomSource);
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    public static void ValidatePositiveFinite(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(name, "Value must be finite and positive.");
        }
    }
}
