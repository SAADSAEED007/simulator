namespace QueueSimulator.Desktop.Services;

/// <summary>Tracks an actively executing background run separately from the engine's last event state.</summary>
public sealed class SimulationRunStatus
{
    private int _isActive;
    private int _shutdownStopRequested;
    private int _isPaused;
    private int _wasStopped;

    /// <summary>Shared by all desktop readers and writers that touch mutable engine state.</summary>
    public object SyncRoot { get; } = new();

    public bool IsActive => Volatile.Read(ref _isActive) != 0;

    public bool ShutdownStopRequested => Volatile.Read(ref _shutdownStopRequested) != 0;
    public bool IsPaused => Volatile.Read(ref _isPaused) != 0;
    public bool WasStopped => Volatile.Read(ref _wasStopped) != 0;

    public event Action? ActiveStateChanged;
    public event Action? ShutdownStopRequestedChanged;

    public bool TryBeginRun()
    {
        lock (SyncRoot)
        {
            if (Interlocked.CompareExchange(ref _isActive, 1, 0) != 0) return false;
            Volatile.Write(ref _shutdownStopRequested, 0);
            Volatile.Write(ref _isPaused, 0);
            Volatile.Write(ref _wasStopped, 0);
        }
        ActiveStateChanged?.Invoke();
        return true;
    }

    public void SetActive(bool active)
    {
        int value = active ? 1 : 0;
        bool changed;
        lock (SyncRoot) changed = Interlocked.Exchange(ref _isActive, value) != value;
        if (changed) ActiveStateChanged?.Invoke();
    }

    public void SetPaused(bool paused)
    {
        lock (SyncRoot) Volatile.Write(ref _isPaused, paused ? 1 : 0);
    }

    public void SetStopped(bool stopped)
    {
        lock (SyncRoot) Volatile.Write(ref _wasStopped, stopped ? 1 : 0);
    }

    public void RequestShutdownStop()
    {
        if (Interlocked.Exchange(ref _shutdownStopRequested, 1) == 0)
            ShutdownStopRequestedChanged?.Invoke();
    }
}
