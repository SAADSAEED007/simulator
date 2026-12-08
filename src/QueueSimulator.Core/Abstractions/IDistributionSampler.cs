using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Samples positive durations (e.g., interarrival or service times) from a configured distribution.
/// </summary>
public interface IDistributionSampler
{
    DistributionType DistributionType { get; }

    DistributionMoments Moments { get; }

    double Sample(IRandomSource randomSource);
}

