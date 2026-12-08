using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Analysis;

/// <summary>Numerically stable shared CDF/PMF implementation for coursework GOF and later distribution tools.</summary>
public sealed class DistributionCdfService : IDistributionCdfService
{
    private const int MaxIterations = 100_000;
    private const double Epsilon = 2e-15;
    private const double Tiny = 1e-300;

    public double CumulativeProbability(GoodnessOfFitDistribution distribution, double value)
    {
        Validate(distribution);
        if (double.IsNaN(value)) throw new ArgumentOutOfRangeException(nameof(value));
        return distribution.Type switch
        {
            GoodnessOfFitDistributionType.Categorical => throw new NotSupportedException("Categorical references expose category probabilities rather than a numeric CDF."),
            GoodnessOfFitDistributionType.Poisson => value < 0 ? 0 : PoissonCdf(distribution.PoissonMean, Math.Floor(value)),
            GoodnessOfFitDistributionType.Exponential => value <= 0 ? 0 : OneMinusExpNegative(distribution.Rate * value),
            GoodnessOfFitDistributionType.Uniform => value <= distribution.Minimum ? 0 : value >= distribution.Maximum ? 1 :
                (value - distribution.Minimum) / (distribution.Maximum - distribution.Minimum),
            GoodnessOfFitDistributionType.Normal => StandardNormalCdf((value - distribution.Mean) / distribution.StandardDeviation),
            GoodnessOfFitDistributionType.PositiveTruncatedNormal => TruncatedNormalCdf(distribution, value),
            GoodnessOfFitDistributionType.Gamma => value <= 0 ? 0 : RegularizedGammaP(distribution.Shape, value / distribution.Scale),
            GoodnessOfFitDistributionType.Erlang => value <= 0 ? 0 : RegularizedGammaP(distribution.ErlangShape, value * distribution.Rate),
            _ => throw new NotSupportedException($"Classical CDF is unavailable for {distribution.Type}.")
        };
    }

    public double ProbabilityMass(GoodnessOfFitDistribution distribution, int value)
    {
        Validate(distribution);
        if (distribution.Type == GoodnessOfFitDistributionType.Categorical)
        {
            IReadOnlyList<double> probabilities = distribution.CategoryProbabilities!;
            if (value < 0 || value >= probabilities.Count) return 0;
            return probabilities[value];
        }
        if (distribution.Type != GoodnessOfFitDistributionType.Poisson)
            throw new NotSupportedException("Probability mass is available only for the discrete Poisson reference distribution.");
        if (value < 0) return 0;
        double log = -distribution.PoissonMean + value * Math.Log(distribution.PoissonMean) - LogGamma(value + 1);
        return Math.Exp(log);
    }

    public double IntervalProbability(GoodnessOfFitDistribution distribution, GoodnessOfFitBinSpec bin)
    {
        ArgumentNullException.ThrowIfNull(bin);
        Validate(distribution);
        if (bin.SuppliedProbability is double supplied)
        {
            if (!double.IsFinite(supplied) || supplied < 0 || supplied > 1)
                throw new ArgumentOutOfRangeException(nameof(bin), "Supplied probability must be in [0,1].");
            return supplied;
        }

        if (distribution.Type == GoodnessOfFitDistributionType.Categorical)
        {
            if (bin.DiscreteValue is not int category || category < 0 || category >= distribution.CategoryProbabilities!.Count)
                throw new ArgumentException("A categorical bin must identify a valid category index.", nameof(bin));
            return distribution.CategoryProbabilities[category];
        }

        if (distribution.Type == GoodnessOfFitDistributionType.Poisson)
        {
            if (bin.IsUpperTail)
            {
                int start = checked((int)Math.Ceiling(bin.LowerBound ?? 0));
                return Math.Clamp(1 - PoissonCdf(distribution.PoissonMean, start - 1), 0, 1);
            }
            if (bin.DiscreteValue is int value) return ProbabilityMass(distribution, value);
            int lower = checked((int)Math.Ceiling(bin.LowerBound ?? 0));
            int upperExclusive = checked((int)Math.Ceiling(bin.UpperBound ?? (lower + 1)));
            double sum = 0;
            for (int current = lower; current < upperExclusive; current++) sum += ProbabilityMass(distribution, current);
            return sum;
        }

        if (bin.DiscreteValue is not null || bin.IsUpperTail && distribution.Type == GoodnessOfFitDistributionType.Poisson)
            throw new ArgumentException("Discrete categories do not match a continuous reference distribution.", nameof(bin));
        if (distribution.Type == GoodnessOfFitDistributionType.Exponential && bin.LowerBound is double expLower && expLower >= 0)
        {
            double lowerSurvival = Math.Exp(-distribution.Rate * expLower);
            return bin.UpperBound is double expUpper
                ? lowerSurvival * OneMinusExpNegative(distribution.Rate * (expUpper - expLower))
                : lowerSurvival;
        }
        if (distribution.Type is GoodnessOfFitDistributionType.Normal or GoodnessOfFitDistributionType.PositiveTruncatedNormal)
        {
            double lowerZ = bin.LowerBound is double normalLower
                ? (normalLower - distribution.Mean) / distribution.StandardDeviation : double.NegativeInfinity;
            double upperZ = bin.UpperBound is double normalUpper
                ? (normalUpper - distribution.Mean) / distribution.StandardDeviation : double.PositiveInfinity;
            double numerator = lowerZ >= 0
                ? StandardNormalSurvival(lowerZ) - (double.IsPositiveInfinity(upperZ) ? 0 : StandardNormalSurvival(upperZ))
                : (double.IsPositiveInfinity(upperZ) ? 1 : StandardNormalCdf(upperZ)) - (double.IsNegativeInfinity(lowerZ) ? 0 : StandardNormalCdf(lowerZ));
            if (distribution.Type == GoodnessOfFitDistributionType.PositiveTruncatedNormal)
                numerator /= StandardNormalSurvival(-distribution.Mean / distribution.StandardDeviation);
            return Math.Clamp(numerator, 0, 1);
        }
        if ((distribution.Type is GoodnessOfFitDistributionType.Gamma or GoodnessOfFitDistributionType.Erlang) && bin.LowerBound is double gammaLower && gammaLower >= 0)
        {
            double shape = distribution.Type == GoodnessOfFitDistributionType.Gamma ? distribution.Shape : distribution.ErlangShape;
            double scale = distribution.Type == GoodnessOfFitDistributionType.Gamma ? distribution.Scale : 1 / distribution.Rate;
            double lowerTail = RegularizedGammaQ(shape, gammaLower / scale);
            return bin.UpperBound is double gammaUpper
                ? Math.Clamp(lowerTail - RegularizedGammaQ(shape, gammaUpper / scale), 0, 1)
                : lowerTail;
        }
        double lowerCdf = bin.LowerBound is double lo ? CumulativeProbability(distribution, lo) : 0;
        double upperCdf = bin.UpperBound is double hi ? CumulativeProbability(distribution, hi) : 1;
        double probability = upperCdf - lowerCdf;
        if (!double.IsFinite(probability) || probability < -1e-12)
            throw new ArgumentException("Bin boundaries are invalid for the requested distribution.", nameof(bin));
        return Math.Clamp(probability, 0, 1);
    }

    internal static double ChiSquareSurvival(double statistic, int degreesOfFreedom) =>
        RegularizedGammaQ(degreesOfFreedom / 2.0, statistic / 2.0);

    internal static double ChiSquareCriticalValue(double alpha, int degreesOfFreedom)
    {
        double low = 0;
        double high = Math.Max(1, degreesOfFreedom);
        while (ChiSquareSurvival(high, degreesOfFreedom) > alpha)
        {
            high *= 2;
            if (!double.IsFinite(high)) throw new ArithmeticException("Critical value could not be bracketed.");
        }
        for (int i = 0; i < 180; i++)
        {
            double mid = low + (high - low) / 2;
            if (ChiSquareSurvival(mid, degreesOfFreedom) > alpha) low = mid;
            else high = mid;
        }
        return (low + high) / 2;
    }

    internal static double RegularizedGammaP(double a, double x)
    {
        if (a <= 0 || !double.IsFinite(a) || x < 0 || double.IsNaN(x)) throw new ArgumentOutOfRangeException();
        if (x == 0) return 0;
        if (double.IsPositiveInfinity(x)) return 1;
        if (x >= a + 1) return 1 - RegularizedGammaQContinuedFraction(a, x);
        double sum = 1 / a;
        double term = sum;
        double ap = a;
        for (int n = 1; n <= MaxIterations; n++)
        {
            ap++;
            term *= x / ap;
            sum += term;
            if (Math.Abs(term) <= Math.Abs(sum) * Epsilon) break;
            if (n == MaxIterations) throw new ArithmeticException("Incomplete gamma series did not converge.");
        }
        return Math.Clamp(sum * Math.Exp(-x + a * Math.Log(x) - LogGamma(a)), 0, 1);
    }

    internal static double RegularizedGammaQ(double a, double x)
    {
        if (x < a + 1) return 1 - RegularizedGammaP(a, x);
        return RegularizedGammaQContinuedFraction(a, x);
    }

    private static double RegularizedGammaQContinuedFraction(double a, double x)
    {
        double b = x + 1 - a;
        double c = 1 / Tiny;
        double d = 1 / Math.Max(Math.Abs(b), Tiny) * Math.Sign(b == 0 ? 1 : b);
        double h = d;
        for (int i = 1; i <= MaxIterations; i++)
        {
            double an = -i * (i - a);
            b += 2;
            d = an * d + b;
            if (Math.Abs(d) < Tiny) d = Tiny;
            c = b + an / c;
            if (Math.Abs(c) < Tiny) c = Tiny;
            d = 1 / d;
            double delta = d * c;
            h *= delta;
            if (Math.Abs(delta - 1) <= Epsilon)
                return Math.Clamp(Math.Exp(-x + a * Math.Log(x) - LogGamma(a)) * h, 0, 1);
        }
        throw new ArithmeticException("Incomplete gamma continued fraction did not converge.");
    }

    private static double PoissonCdf(double mean, double floorValue)
    {
        if (floorValue < 0) return 0;
        if (floorValue >= int.MaxValue) return 1;
        return RegularizedGammaQ(floorValue + 1, mean);
    }

    private static double TruncatedNormalCdf(GoodnessOfFitDistribution d, double value)
    {
        if (value <= 0) return 0;
        double atZero = StandardNormalCdf(-d.Mean / d.StandardDeviation);
        double numerator = StandardNormalCdf((value - d.Mean) / d.StandardDeviation) - atZero;
        return Math.Clamp(numerator / (1 - atZero), 0, 1);
    }

    private static double StandardNormalCdf(double z)
    {
        double tail = 0.5 * RegularizedGammaQ(0.5, z * z / 2);
        return z < 0 ? tail : 1 - tail;
    }

    private static double StandardNormalSurvival(double z) =>
        z <= 0 ? 1 - StandardNormalCdf(z) : 0.5 * RegularizedGammaQ(0.5, z * z / 2);

    private static double OneMinusExpNegative(double x)
    {
        if (x < 1e-5)
        {
            double x2 = x * x;
            return x - x2 / 2 + x2 * x / 6 - x2 * x2 / 24 + x2 * x2 * x / 120;
        }
        return 1 - Math.Exp(-x);
    }

    private static double LogGamma(double z)
    {
        double[] coefficients = [676.5203681218851, -1259.1392167224028, 771.32342877765313,
            -176.61502916214059, 12.507343278686905, -0.13857109526572012,
            9.9843695780195716e-6, 1.5056327351493116e-7];
        if (z < 0.5) return Math.Log(Math.PI) - Math.Log(Math.Sin(Math.PI * z)) - LogGamma(1 - z);
        z -= 1;
        double x = 0.99999999999980993;
        for (int i = 0; i < coefficients.Length; i++) x += coefficients[i] / (z + i + 1);
        double t = z + coefficients.Length - 0.5;
        return 0.5 * Math.Log(2 * Math.PI) + (z + 0.5) * Math.Log(t) - t + Math.Log(x);
    }

    private static void Validate(GoodnessOfFitDistribution d)
    {
        ArgumentNullException.ThrowIfNull(d);
        switch (d.Type)
        {
            case GoodnessOfFitDistributionType.Poisson: Positive(d.PoissonMean, nameof(d.PoissonMean)); break;
            case GoodnessOfFitDistributionType.Categorical:
                if (d.CategoryProbabilities is null || d.CategoryProbabilities.Count < 2 ||
                    d.CategoryProbabilities.Any(p => !double.IsFinite(p) || p < 0) ||
                    Math.Abs(d.CategoryProbabilities.Sum() - 1) > 1e-12)
                    throw new ArgumentException("Categorical reference probabilities must be non-negative, contain at least two categories, and sum to one.");
                break;
            case GoodnessOfFitDistributionType.Exponential: Positive(d.Rate, nameof(d.Rate)); break;
            case GoodnessOfFitDistributionType.Uniform:
                if (!double.IsFinite(d.Minimum) || !double.IsFinite(d.Maximum) || d.Maximum <= d.Minimum) throw new ArgumentException("Uniform bounds require finite minimum < maximum.");
                break;
            case GoodnessOfFitDistributionType.Normal:
            case GoodnessOfFitDistributionType.PositiveTruncatedNormal:
                if (!double.IsFinite(d.Mean) || !double.IsFinite(d.StandardDeviation) || d.StandardDeviation <= 0) throw new ArgumentException("Normal mean must be finite and standard deviation positive and finite.");
                break;
            case GoodnessOfFitDistributionType.Gamma:
                Positive(d.Shape, nameof(d.Shape)); Positive(d.Scale, nameof(d.Scale)); break;
            case GoodnessOfFitDistributionType.Erlang:
                if (d.ErlangShape < 1) throw new ArgumentOutOfRangeException(nameof(d.ErlangShape)); Positive(d.Rate, nameof(d.Rate)); break;
            default: throw new NotSupportedException($"Classical goodness-of-fit CDF is not applicable to {d.Type}.");
        }
    }

    private static void Positive(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(name, "Parameter must be finite and positive.");
    }
}
