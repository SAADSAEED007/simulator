namespace QueueSimulator.Core.Models;

public sealed record DistributionMoments(double Mean, double Variance)
{
    public double StandardDeviation => Math.Sqrt(Variance);

    public double SquaredCoefficientOfVariation => Mean > 0 ? Variance / (Mean * Mean) : double.NaN;
}
