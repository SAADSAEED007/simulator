using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Random;

/// <summary>
/// Creates <see cref="IDistributionSampler"/> instances from <see cref="DistributionConfiguration"/>.
/// </summary>
public static class DistributionSamplerFactory
{
    public static IDistributionSampler Create(DistributionConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        configuration.Validate(nameof(configuration));

        return configuration.DistributionType switch
        {
            DistributionType.Exponential => new ExponentialSampler(configuration.Rate),
            DistributionType.Deterministic => new DeterministicSampler(configuration.Mean),
            DistributionType.Uniform => new UniformSampler(configuration.Minimum, configuration.Maximum),
            DistributionType.Normal => new NormalSampler(configuration.Mean, configuration.StandardDeviation),
            DistributionType.Gamma => CreateGamma(configuration),
            DistributionType.Erlang => new ErlangSampler(configuration.Shape, configuration.Rate),
            DistributionType.Poisson => new PoissonInterarrivalSampler(configuration.PoissonLambda, configuration.PoissonTimeStep),
            DistributionType.Empirical => new EmpiricalSampler(configuration.Observations!),
            _ => throw new NotSupportedException(
                $"Distribution '{configuration.DistributionType}' is a category or is not supported by the sampler factory.")
        };
    }

    private static IDistributionSampler CreateGamma(DistributionConfiguration configuration)
    {
        if (configuration.GammaShape > 0 && configuration.Scale > 0)
        {
            return new GammaSampler(configuration.GammaShape, configuration.Scale);
        }

        double shape = configuration.Mean * configuration.Mean / configuration.Variance;
        double scale = configuration.Variance / configuration.Mean;
        return new GammaSampler(shape, scale);
    }
}

