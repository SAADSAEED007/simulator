using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Samples durations (e.g., interarrival or service times) from a configured distribution.
/// Discrete Poisson interarrival sampling may produce zero; configured service samplers remain positive.
/// </summary>
public interface IDistributionSampler
{
    DistributionType DistributionType { get; }

    DistributionMoments Moments { get; }

    double Sample(IRandomSource randomSource);
}

