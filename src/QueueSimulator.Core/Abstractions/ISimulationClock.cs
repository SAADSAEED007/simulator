namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Maintains the monotonic simulation clock.
/// </summary>
public interface ISimulationClock
{
    double CurrentTime { get; }

    void AdvanceTo(double targetTime);

    void Reset();
}

