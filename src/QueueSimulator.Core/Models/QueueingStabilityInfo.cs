namespace QueueSimulator.Core.Models;

public sealed record QueueingStabilityInfo(
    double MeanInterarrivalTime,
    double MeanServiceTime,
    double ArrivalRate,
    double ServiceRatePerServer,
    double TrafficIntensity,
    bool IsOverloaded);
