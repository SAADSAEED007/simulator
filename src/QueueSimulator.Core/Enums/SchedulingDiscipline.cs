namespace QueueSimulator.Core.Enums;

/// <summary>
/// Queue scheduling disciplines for selecting the next customer.
/// </summary>
public enum SchedulingDiscipline
{
    FirstComeFirstServed,
    NonPreemptivePriority,
    PreemptivePriority
}

