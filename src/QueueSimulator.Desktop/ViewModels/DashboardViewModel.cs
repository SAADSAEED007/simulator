using System.Collections.ObjectModel;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Events;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly ISimulationEngine _engine;
    private readonly SimulationRunStatus? _runStatus;

    [ObservableProperty]
    private SimulationState _simulationState;

    [ObservableProperty]
    private double _currentClock;

    [ObservableProperty]
    private int _queuedCustomersCount;

    [ObservableProperty]
    private int _busyServersCount;

    [ObservableProperty]
    private int _totalServersCount;

    [ObservableProperty]
    private int _futureEventsCount;

    [ObservableProperty]
    private int _completedCustomersCount;

    [ObservableProperty] private int _totalArrivalsCount;
    [ObservableProperty] private double _averageWaitingTime;
    [ObservableProperty] private double _averageTurnaroundTime;
    [ObservableProperty] private double _averageResponseTime;
    [ObservableProperty] private double _averageQueueLength;
    [ObservableProperty] private double _averageNumberInSystem;
    [ObservableProperty] private double _throughput;
    [ObservableProperty] private double _overallUtilization;
    [ObservableProperty] private double _initialWaitingProbability;
    [ObservableProperty] private double _anyWaitingProbability;
    [ObservableProperty] private double _emptySystemFraction;
    [ObservableProperty] private double _allBusyFraction;
    [ObservableProperty] private string _displayState = SimulationState.NotStarted.ToString();
    [ObservableProperty] private string _timeUnitLabel = "simulation time units";

    [ObservableProperty]
    private string _statusMessage = "Configure a simulation in Setup or initialize the engine to begin.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunToCompletionCommand))]
    [NotifyCanExecuteChangedFor(nameof(StepCommand))]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResetCommand))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand))]
    private bool _isPaused;

    [ObservableProperty] private double _progress;

    public ObservableCollection<SimulationEvent> UpcomingEvents { get; } = [];

    public DashboardViewModel(ISimulationEngine engine, SimulationRunStatus? runStatus = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _runStatus = runStatus;
        RefreshFromEngine();
    }

    partial void OnIsPausedChanged(bool value) =>
        DisplayState = value ? "Paused" : _hasStopped ? "Stopped (partial results)" : SimulationState.ToString();

    partial void OnSimulationStateChanged(SimulationState value) =>
        DisplayState = _hasStopped ? "Stopped (partial results)" : IsPaused ? "Paused" : value.ToString();

    [RelayCommand(CanExecute = nameof(CanStep))]
    private void Step()
    {
        if (_engine.State == SimulationState.NotStarted)
        {
            StatusMessage = "Engine is not initialized. Use Simulation Setup to initialize a configuration first.";
            return;
        }

        bool hasMore = _engine.Step();
        RefreshFromEngine();
        StatusMessage = hasMore
            ? $"Processed event at t = {_engine.CurrentTime:F4}."
            : $"Simulation completed at t = {_engine.CurrentTime:F4}.";
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunToCompletionAsync()
    {
        if (_engine.State == SimulationState.NotStarted)
        {
            StatusMessage = "Engine is not initialized. Use Simulation Setup to initialize a configuration first.";
            return;
        }

        IsRunning = true;
        _runStatus?.SetActive(true);
        IsPaused = false;
        _pauseRequested = false;
        _stopRequested = false;
        StatusMessage = "Simulation is running. The dashboard remains responsive; progress refreshes periodically.";
        SimulationStatistics? latestSnapshot = null;
        try
        {
            latestSnapshot = _engine.GetSnapshot();
            while (_engine.State != SimulationState.Completed)
            {
                if (_stopRequested) break;
                if (_pauseRequested)
                {
                    StatusMessage = $"Paused at t={_engine.CurrentTime:F4}. Resume or stop the partial run.";
                    await Task.Delay(60);
                    continue;
                }

                await Task.Run(() => ProcessEventBatch(500));
                latestSnapshot = await Task.Run(_engine.GetSnapshot);
                RefreshFromEngine(latestSnapshot);
                UpdateProgress();
            }

            latestSnapshot = await Task.Run(_engine.GetSnapshot);
            RefreshFromEngine(latestSnapshot);
            UpdateProgress();
            StatusMessage = _stopRequested
                ? $"Stopped at t={latestSnapshot.TotalSimulationTime:F4}. Results are partial ({latestSnapshot.CompletedCustomers} completed)."
                : $"Simulation completed at t={latestSnapshot.TotalSimulationTime:F4} ({latestSnapshot.CompletedCustomers} completed).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Simulation stopped after an error: {ex.Message}";
        }
        finally
        {
            IsRunning = false;
            _runStatus?.SetActive(false);
            IsPaused = false;
            if (latestSnapshot is not null) RefreshFromEngine(latestSnapshot);
        }
    }

    private volatile bool _stopRequested;
    private volatile bool _pauseRequested;
    private bool _hasStopped;

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause()
    {
        _pauseRequested = true;
        IsPaused = true;
    }

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume()
    {
        _pauseRequested = false;
        IsPaused = false;
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _stopRequested = true;
        _hasStopped = true;
        DisplayState = "Stopped (partial results)";
        StatusMessage = "Stopping after the current event batch; completed work will be kept as partial results.";
        IsPaused = false;
        _pauseRequested = false;
    }

    [RelayCommand(CanExecute = nameof(CanReset))]
    private void Reset()
    {
        if (_engine.Configuration is null)
        {
            StatusMessage = "Initialize a simulation in Setup before resetting.";
            return;
        }
        _engine.Initialize(_engine.Configuration);
        _hasStopped = false;
        Progress = 0;
        StatusMessage = "Simulation reset. Prior results and graph data are cleared.";
        RefreshFromEngine();
    }

    private bool CanRun() => !IsRunning && !_hasStopped && _engine.State is not (SimulationState.NotStarted or SimulationState.Completed);
    private bool CanStep() => !IsRunning && _engine.State is not (SimulationState.NotStarted or SimulationState.Completed);
    private bool CanPause() => IsRunning && !IsPaused;
    private bool CanResume() => IsRunning && IsPaused;
    private bool CanStop() => IsRunning;
    private bool CanReset() => !IsRunning && _engine.Configuration is not null;

    private int ProcessEventBatch(int maximumEvents)
    {
        int processed = 0;
        while (processed < maximumEvents && !_stopRequested && !_pauseRequested &&
               _engine.State != SimulationState.Completed)
        {
            processed++;
            if (!_engine.Step()) break;
        }
        return processed;
    }

    public void RefreshFromEngine(SimulationStatistics? suppliedSnapshot = null)
    {
        SimulationState = _engine.State;
        DisplayState = _hasStopped ? "Stopped (partial results)" : IsPaused ? "Paused" : SimulationState.ToString();
        CurrentClock = _engine.CurrentTime;
        QueuedCustomersCount = _engine.CustomerQueue.Count;
        BusyServersCount = _engine.ServerPool.BusyCount;
        TotalServersCount = _engine.ServerPool.Capacity;
        FutureEventsCount = _engine.FutureEventList.Count;

        SimulationStatistics snapshot = suppliedSnapshot ?? _engine.GetSnapshot();
        TimeUnitLabel = _engine.Configuration?.TimeUnitLabel ?? "simulation time units";
        CompletedCustomersCount = snapshot.CompletedCustomers;
        TotalArrivalsCount = snapshot.TotalArrivals;
        AverageWaitingTime = snapshot.AverageWaitingTime;
        AverageTurnaroundTime = snapshot.AverageTurnaroundTime;
        AverageResponseTime = snapshot.AverageResponseTime;
        AverageQueueLength = snapshot.TimeWeightedAverageQueueLength;
        AverageNumberInSystem = snapshot.TimeWeightedAverageNumberInSystem;
        Throughput = snapshot.Throughput;
        OverallUtilization = snapshot.OverallCapacityUtilization;
        InitialWaitingProbability = snapshot.ProbabilityAnArrivalWaited;
        AnyWaitingProbability = snapshot.ProbabilityCustomerExperiencedAnyWaiting;
        EmptySystemFraction = snapshot.ProbabilitySystemEmpty;
        AllBusyFraction = snapshot.ProbabilityAllServersBusy;
        UpdateProgress();

        UpcomingEvents.Clear();
        foreach (SimulationEvent evt in _engine.FutureEventList.GetOrderedEvents().Take(15))
        {
            UpcomingEvents.Add(evt);
        }
    }

    private void UpdateProgress()
    {
        SimulationConfiguration? config = _engine.Configuration;
        if (config?.MaxSimulationTime is double horizon && horizon > 0)
            Progress = Math.Clamp(_engine.CurrentTime / horizon, 0, 1);
        else if (config?.MaxCustomers is int maximum && maximum > 0)
            Progress = Math.Clamp((double)_engine.GetSnapshot().TotalArrivals / maximum, 0, 1);
        else Progress = _engine.State == SimulationState.Completed ? 1 : 0;
    }
}

