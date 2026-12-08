namespace QueueSimulator.Core.Models;

public sealed record ManualCustomerRecord(
    int Id,
    double ArrivalTime,
    double ServiceDuration,
    int Priority = 0);
