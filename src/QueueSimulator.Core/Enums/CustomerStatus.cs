namespace QueueSimulator.Core.Enums;

/// <summary>
/// Lifecycle status of a customer within the queueing system.
/// </summary>
public enum CustomerStatus
{
    Waiting,
    InService,
    Preempted,
    Completed
}

