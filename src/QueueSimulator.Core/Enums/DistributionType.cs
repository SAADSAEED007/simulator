namespace QueueSimulator.Core.Enums;

/// <summary>
/// Probability distributions for interarrival and service times.
/// </summary>
public enum DistributionType
{
    Exponential,
    Deterministic,
    Uniform,
    Normal,
    Gamma,
    Erlang,
    Empirical,
    General,
    Poisson
}

