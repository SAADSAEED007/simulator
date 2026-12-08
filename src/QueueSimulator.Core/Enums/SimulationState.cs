namespace QueueSimulator.Core.Enums;

/// <summary>
/// Execution state of the discrete event simulation engine.
/// </summary>
public enum SimulationState
{
    NotStarted,
    Initialized,
    Running,
    Paused,
    Completed
}

