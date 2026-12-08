using QueueSimulator.Core.Abstractions;

namespace QueueSimulator.Engine.Simulation;

/// <summary>
/// Monotonic discrete-event simulation clock.
/// </summary>
public sealed class SimulationClock : ISimulationClock
{
    public double CurrentTime { get; private set; }

    public void AdvanceTo(double targetTime)
    {
        if (double.IsNaN(targetTime) || double.IsInfinity(targetTime))
        {
            throw new ArgumentOutOfRangeException(nameof(targetTime), "Target time must be finite.");
        }

        if (targetTime < CurrentTime)
        {
            throw new InvalidOperationException(
                $"Simulation clock cannot move backwards from {CurrentTime} to {targetTime}.");
        }

        CurrentTime = targetTime;
    }

    public void Reset() => CurrentTime = 0;
}

