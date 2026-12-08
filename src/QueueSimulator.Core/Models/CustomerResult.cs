using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record CustomerResult(
    int Id,
    double ArrivalTime,
    double? InterarrivalTime,
    double RequiredServiceDuration,
    double RemainingServiceTime,
    double? FirstServiceStartTime,
    double? DepartureTime,
    double? WaitingTime,
    double? TurnaroundTime,
    double? ResponseTime,
    int? AssignedServerId,
    CustomerStatus Status,
    int Priority,
    int PreemptionCount);
