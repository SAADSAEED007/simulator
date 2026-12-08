using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>
/// Parameters describing an interarrival or service time probability distribution.
/// </summary>
public sealed class DistributionConfiguration
{
    public const double MaximumPoissonLambda = 700.0;
    public DistributionType DistributionType { get; init; } = DistributionType.Exponential;

    /// <summary>
    /// Rate parameter (lambda or mu) for Exponential and Erlang distributions.
    /// </summary>
    public double Rate { get; init; } = 1.0;

    /// <summary>Mean discrete interval count per step for Poisson arrivals.</summary>
    public double PoissonLambda { get; init; } = 1.8;

    /// <summary>Length of one discrete interval step in configured time units.</summary>
    public double PoissonTimeStep { get; init; } = 1.0;

    /// <summary>
    /// Mean value for Deterministic or Normal distributions.
    /// </summary>
    public double Mean { get; init; } = 1.0;

    /// <summary>
    /// Standard deviation for Normal distribution.
    /// </summary>
    public double StandardDeviation { get; init; } = 0.1;

    /// <summary>Variance for Gamma configurations expressed by mean and variance.</summary>
    public double Variance { get; init; } = 1.0;

    /// <summary>Optional direct Gamma shape parameter. When zero, Mean/Variance are converted.</summary>
    public double GammaShape { get; init; }

    /// <summary>Optional direct Gamma scale parameter. When zero, Mean/Variance are converted.</summary>
    public double Scale { get; init; }

    /// <summary>
    /// Lower bound for Uniform distribution.
    /// </summary>
    public double Minimum { get; init; }

    /// <summary>
    /// Upper bound for Uniform distribution.
    /// </summary>
    public double Maximum { get; init; } = 1.0;

    /// <summary>
    /// Shape parameter (k) for Erlang distribution.
    /// </summary>
    public int Shape { get; init; } = 1;

    /// <summary>Equal-weight observations for Empirical sampling.</summary>
    public IReadOnlyList<double>? Observations { get; init; }

    public void Validate(string parameterName)
    {
        switch (DistributionType)
        {
            case DistributionType.Exponential:
                if (double.IsNaN(Rate) || double.IsInfinity(Rate) || Rate <= 0)
                {
                    throw new ArgumentException($"{parameterName}: Exponential distribution requires a finite Rate > 0.", parameterName);
                }
                break;

            case DistributionType.Deterministic:
                if (double.IsNaN(Mean) || double.IsInfinity(Mean) || Mean <= 0)
                {
                    throw new ArgumentException($"{parameterName}: Deterministic distribution requires a finite Mean > 0.", parameterName);
                }
                break;

            case DistributionType.Uniform:
                if (!double.IsFinite(Minimum) || !double.IsFinite(Maximum) || Minimum < 0 || Maximum <= Minimum)
                {
                    throw new ArgumentException($"{parameterName}: Uniform distribution requires 0 <= Minimum < Maximum.", parameterName);
                }
                break;

            case DistributionType.Normal:
                if (!double.IsFinite(Mean) || Mean <= 0 || !double.IsFinite(StandardDeviation) || StandardDeviation <= 0)
                {
                    throw new ArgumentException($"{parameterName}: Normal distribution requires finite Mean > 0 and StandardDeviation > 0.", parameterName);
                }
                break;

            case DistributionType.Gamma:
                bool directGamma = GammaShape > 0 || Scale > 0;
                if (directGamma)
                {
                    if (!double.IsFinite(GammaShape) || GammaShape <= 0 || !double.IsFinite(Scale) || Scale <= 0)
                    {
                        throw new ArgumentException($"{parameterName}: Gamma shape and scale must be finite and positive.", parameterName);
                    }
                }
                else if (!double.IsFinite(Mean) || Mean <= 0 || !double.IsFinite(Variance) || Variance <= 0)
                {
                    throw new ArgumentException($"{parameterName}: Gamma Mean and Variance must be finite and positive.", parameterName);
                }
                break;

            case DistributionType.Erlang:
                if (Shape < 1 || !double.IsFinite(Rate) || Rate <= 0)
                {
                    throw new ArgumentException($"{parameterName}: Erlang distribution requires Shape >= 1 and Rate > 0.", parameterName);
                }
                break;

            case DistributionType.Poisson:
                if (!double.IsFinite(PoissonLambda) || PoissonLambda <= 0 || PoissonLambda > MaximumPoissonLambda)
                {
                    throw new ArgumentException(
                        $"{parameterName}: discrete Poisson lambda must be finite, greater than zero, and no greater than {MaximumPoissonLambda:G}.",
                        parameterName);
                }
                if (!double.IsFinite(PoissonTimeStep) || PoissonTimeStep <= 0 ||
                    !double.IsFinite(PoissonLambda * PoissonTimeStep) || PoissonLambda * PoissonTimeStep <= 0 ||
                    !double.IsFinite(PoissonLambda * PoissonTimeStep * PoissonTimeStep) ||
                    PoissonLambda * PoissonTimeStep * PoissonTimeStep <= 0)
                {
                    throw new ArgumentException($"{parameterName}: discrete Poisson time step and effective moments must be finite and positive.", parameterName);
                }
                break;

            case DistributionType.General:
                throw new NotSupportedException("General is a model category, not a concrete sampling algorithm. Select a supported distribution.");

            case DistributionType.Empirical:
                if (Observations is null || Observations.Count == 0 || Observations.Any(v => !double.IsFinite(v) || v <= 0))
                {
                    throw new ArgumentException($"{parameterName}: Empirical observations must be non-empty, finite, and positive.", parameterName);
                }
                break;

            default:
                throw new ArgumentOutOfRangeException(parameterName, $"Unsupported distribution type: {DistributionType}.");
        }
    }
}

