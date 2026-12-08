namespace QueueSimulator.Desktop.Services;

/// <summary>Tracks an actively executing background run separately from the engine's last event state.</summary>
public sealed class SimulationRunStatus
{
    private int _isActive;
    public bool IsActive => Volatile.Read(ref _isActive) != 0;
    public void SetActive(bool active) => Volatile.Write(ref _isActive, active ? 1 : 0);
}
