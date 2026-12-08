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
    private readonly SimulationRunStatus _runStatus;
    private readonly INavigationService? _navigation;
    private readonly Func<string, bool>? _confirmReset;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private CancellationTokenSource? _pacingDelayCancellation;
    private TaskCompletionSource? _resumeSignal;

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
    private int _maxObservedQueueLength;

    [ObservableProperty]
    private int _completedCustomersCount;

    [ObservableProperty] private int _totalArrivalsCount;
    [ObservableProperty] private int _unfinishedCustomersCount;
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
    [ObservableProperty] private string _configurationSummary = "No simulation has been prepared.";
    [ObservableProperty] private string _terminationSummary = string.Empty;
    [ObservableProperty] private string _progressSummary = string.Empty;
    [ObservableProperty] private string _meanWaitingDisplay = "—";
    [ObservableProperty] private string _meanTurnaroundDisplay = "—";
    [ObservableProperty] private string _utilizationDisplay = "—";
    [ObservableProperty] private string _queueLengthDisplay = "—";
    [ObservableProperty] private string _meanResponseDisplay = "—";
    [ObservableProperty] private string _throughputDisplay = "—";
    [ObservableProperty] private string _numberInSystemDisplay = "—";
    [ObservableProperty] private string _initialWaitingDisplay = "—";
    [ObservableProperty] private string _anyWaitingDisplay = "—";
    [ObservableProperty] private string _emptySystemDisplay = "—";
    [ObservableProperty] private string _allBusyDisplay = "—";
    [ObservableProperty] private string _interarrivalDisplay = "—";
    [ObservableProperty] private string _serviceRequirementDisplay = "—";
    [ObservableProperty] private string _observedBusyDisplay = "—";
    [ObservableProperty] private string _observedIdleDisplay = "—";
    [ObservableProperty] private string _preemptionDisplay = "0";
    [ObservableProperty] private string _maxQueueDisplay = "—";
    [ObservableProperty] private bool _progressIsIndeterminate;
    [ObservableProperty] private bool _hasProgressEndpoint;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StepCommand))]
    private bool _isProcessingBatch;
    [ObservableProperty] private bool _hasPreparedConfiguration;
    [ObservableProperty] private bool _isPriorityRun;
    [ObservableProperty] private bool _isFinalSnapshot;
    [ObservableProperty] private SimulationExecutionSpeed _selectedExecutionSpeed = SimulationExecutionSpeed.Normal;
    [ObservableProperty] private string _queueCustomerSummary = "No customers are waiting.";
    [ObservableProperty] private string _clockDisplay = "0.0000 simulation time units";
    [ObservableProperty] private string _futureEventsSummary = "No simulation is prepared.";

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

    public ObservableCollection<DashboardEventRow> UpcomingEvents { get; } = [];
    public ObservableCollection<DashboardServerStatus> ServerStatuses { get; } = [];
    public ObservableCollection<DashboardQueueCustomer> WaitingCustomers { get; } = [];
    public IReadOnlyList<SimulationExecutionSpeed> ExecutionSpeeds { get; } = Enum.GetValues<SimulationExecutionSpeed>();
    public bool CanChangeExecutionSpeed => !IsRunning || IsPaused && !IsProcessingBatch;
    public bool ShowTerminationSummary => !string.IsNullOrWhiteSpace(TerminationSummary) && IsFinalSnapshot;
    public bool ShowFutureEventsGrid => UpcomingEvents.Count > 0;
    public bool ShowFutureEventsEmptyState => !ShowFutureEventsGrid;
    public bool IsCompleted => SimulationState == SimulationState.Completed;
    public bool ShowConfigureAction => !HasPreparedConfiguration;
    public bool ShowRunAction => CanRun();
    public bool ShowStepAction => CanStep();
    public bool ShowPauseAction => CanPause();
    public bool ShowResumeAction => CanResume();
    public bool ShowStopAction => CanStop();
    public bool ShowResetAction => CanReset();
    public bool ShowResultsAction => HasPreparedConfiguration;
    public bool ShowPrimaryResultsAction => ShowResultsAction && (IsFinalSnapshot || IsCompleted);
    public bool ShowSecondaryResultsAction => ShowResultsAction && !ShowPrimaryResultsAction;
    public bool ShowStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool ShowProgressIndicator => HasProgressEndpoint || IsRunning || IsCompleted;
    public bool ShowPreparedContent => HasPreparedConfiguration;
    public bool ShowSimulationClock => HasPreparedConfiguration;
    public bool ShowSpeedSelector => HasPreparedConfiguration && !IsFinalSnapshot;
    public bool ShowRunCounters => HasPreparedConfiguration;
    public double QueueServerContentHeight => Math.Min(120, Math.Max(
        Math.Max(42, ServerStatuses.Count * 42),
        WaitingCustomers.Count == 0 ? 0 : Math.Min(120, ((WaitingCustomers.Count + 2) / 3) * 34)));

    public DashboardViewModel(ISimulationEngine engine, SimulationRunStatus? runStatus = null,
        INavigationService? navigation = null, Func<string, bool>? confirmReset = null,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _runStatus = runStatus ?? new SimulationRunStatus();
        _navigation = navigation;
        _confirmReset = confirmReset;
        _delayAsync = delayAsync ?? Task.Delay;
        _runStatus.ShutdownStopRequestedChanged += OnShutdownStopRequested;
        RefreshFromEngine();
    }

    partial void OnIsPausedChanged(bool value)
    {
        _runStatus.SetPaused(value);
        DisplayState = GetHumanState(SimulationState);
        PauseCommand.NotifyCanExecuteChanged();
        ResumeCommand.NotifyCanExecuteChanged();
        StepCommand.NotifyCanExecuteChanged();
        NotifyActionVisibility();
        OnPropertyChanged(nameof(CanChangeExecutionSpeed));
        if (HasPreparedConfiguration) UpdateProgress(GetConsistentSnapshot());
    }

    partial void OnSimulationStateChanged(SimulationState value)
    {
        DisplayState = GetHumanState(value);
        RunToCompletionCommand.NotifyCanExecuteChanged();
        StepCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        NotifyActionVisibility();
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(ShowProgressIndicator));
        OnPropertyChanged(nameof(ShowPrimaryResultsAction));
        OnPropertyChanged(nameof(ShowSecondaryResultsAction));
    }

    partial void OnIsRunningChanged(bool value)
    {
        DisplayState = GetHumanState(SimulationState);
        NotifyActionVisibility();
        OnPropertyChanged(nameof(CanChangeExecutionSpeed));
        OnPropertyChanged(nameof(ShowProgressIndicator));
    }
    partial void OnIsProcessingBatchChanged(bool value)
    {
        NotifyActionVisibility();
        OnPropertyChanged(nameof(CanChangeExecutionSpeed));
    }
    partial void OnHasPreparedConfigurationChanged(bool value)
    {
        NotifyActionVisibility();
        OnPropertyChanged(nameof(ShowPreparedContent));
        OnPropertyChanged(nameof(ShowSpeedSelector));
        OnPropertyChanged(nameof(ShowRunCounters));
    }
    partial void OnHasProgressEndpointChanged(bool value) => OnPropertyChanged(nameof(ShowProgressIndicator));
    partial void OnIsFinalSnapshotChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowTerminationSummary));
        OnPropertyChanged(nameof(ShowPrimaryResultsAction));
        OnPropertyChanged(nameof(ShowSecondaryResultsAction));
        OnPropertyChanged(nameof(ShowSpeedSelector));
    }
    partial void OnTerminationSummaryChanged(string value) => OnPropertyChanged(nameof(ShowTerminationSummary));
    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(ShowStatusMessage));

    [RelayCommand(CanExecute = nameof(CanStep))]
    private void Step()
    {
        if (!HasPreparedConfiguration)
        {
            StatusMessage = "Engine is not initialized. Use Simulation Setup to initialize a configuration first.";
            return;
        }

        bool hasMore;
        lock (_runStatus.SyncRoot) hasMore = _engine.Step();
        RefreshFromEngine();
        StatusMessage = hasMore
            ? IsPaused
                ? $"Stepped one event while paused. Clock: {CurrentClock:F4} {TimeUnitLabel}; the run remains paused."
                : $"Processed one event. Clock: {CurrentClock:F4} {TimeUnitLabel}."
            : TerminationSummary;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunToCompletionAsync()
    {
        if (!HasPreparedConfiguration)
        {
            StatusMessage = "Engine is not initialized. Use Simulation Setup to initialize a configuration first.";
            return;
        }

        if (!_runStatus.TryBeginRun())
        {
            StatusMessage = "A simulation run is already active.";
            return;
        }

        IsRunning = true;
        IsPaused = false;
        _pauseRequested = false;
        _stopRequested = false;
        _hasFaulted = false;
        StatusMessage = "Simulation is running. The dashboard remains responsive; progress refreshes periodically.";
        SimulationStatistics? latestSnapshot = null;
        try
        {
            latestSnapshot = GetConsistentSnapshot().Statistics;
            while (GetEngineState() != SimulationState.Completed)
            {
                if (_stopRequested || _runStatus.ShutdownStopRequested) break;
                if (_pauseRequested)
                {
                    if (!IsPaused)
                    {
                        IsPaused = true;
                        StatusMessage = $"Paused at t={CurrentClock:F4} {TimeUnitLabel}. Resume, step one event, or stop and keep partial results.";
                    }
                    _resumeSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await _resumeSignal.Task;
                    _resumeSignal = null;
                    continue;
                }

                IsProcessingBatch = true;
                try
                {
                    int batchSize = SelectedExecutionSpeed == SimulationExecutionSpeed.Fast ? 128 : 1;
                    await Task.Run(() => ProcessEventBatch(batchSize));
                }
                finally { IsProcessingBatch = false; }
                DashboardLiveSnapshot live = GetConsistentSnapshot();
                latestSnapshot = live.Statistics;
                RefreshFromSnapshot(live);
                TimeSpan pacingDelay = GetPacingDelay(SelectedExecutionSpeed);
                if (pacingDelay > TimeSpan.Zero && live.State != SimulationState.Completed &&
                    !_pauseRequested && !_stopRequested && !_runStatus.ShutdownStopRequested)
                    await WaitForPacingAsync(pacingDelay);
            }

            DashboardLiveSnapshot final = GetConsistentSnapshot();
            latestSnapshot = final.Statistics;
            RefreshFromSnapshot(final);
            _hasStopped = _stopRequested || _runStatus.ShutdownStopRequested;
            _runStatus.SetStopped(_hasStopped);
            IsFinalSnapshot = true;
            TerminationSummary = DescribeTermination(final);
            StatusMessage = string.Empty;
        }
        catch (Exception ex)
        {
            _hasFaulted = true;
            _faultMessage = ex.Message;
            StatusMessage = $"Simulation faulted; the last consistent partial snapshot is retained. {ex.Message}";
            DisplayState = "Faulted";
        }
        finally
        {
            IsRunning = false;
            _runStatus.SetActive(false);
            IsPaused = false;
            try { RefreshFromEngine(latestSnapshot); }
            catch (Exception ex)
            {
                _hasFaulted = true;
                _faultMessage = ex.Message;
                DisplayState = "Faulted";
                StatusMessage = $"Simulation faulted while refreshing its final snapshot: {ex.Message}";
            }
        }
    }

    private volatile bool _stopRequested;
    private volatile bool _pauseRequested;
    private bool _hasStopped;
    private bool _hasFaulted;
    private string? _faultMessage;

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause()
    {
        if (_pauseRequested) return;
        _pauseRequested = true;
        _pacingDelayCancellation?.Cancel();
        StatusMessage = "Pausing after the current event…";
        PauseCommand.NotifyCanExecuteChanged();
        NotifyActionVisibility();
    }

    private void OnShutdownStopRequested()
    {
        _pacingDelayCancellation?.Cancel();
        _resumeSignal?.TrySetResult();
    }

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume()
    {
        _pauseRequested = false;
        IsPaused = false;
        StatusMessage = "Simulation resumed.";
        _resumeSignal?.TrySetResult();
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _stopRequested = true;
        _hasStopped = true;
        DisplayState = "Stopping after current event";
        StatusMessage = "Stopping after the current event; consistent partial results will be kept.";
        _pacingDelayCancellation?.Cancel();
        _resumeSignal?.TrySetResult();
        IsPaused = false;
        _pauseRequested = false;
        StopCommand.NotifyCanExecuteChanged();
        NotifyActionVisibility();
    }

    [RelayCommand(CanExecute = nameof(CanReset))]
    private void Reset()
    {
        SimulationConfiguration? configuration;
        lock (_runStatus.SyncRoot) configuration = _engine.Configuration;
        if (configuration is null)
        {
            StatusMessage = "Initialize a simulation in Setup before resetting.";
            return;
        }
        const string prompt = "Reset this run? Customer results, event trace, and analytics will be cleared.";
        bool confirmed = _confirmReset?.Invoke(prompt) ??
            System.Windows.MessageBox.Show(prompt, "Reset simulation?", System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning) == System.Windows.MessageBoxResult.Yes;
        if (!confirmed) return;

        lock (_runStatus.SyncRoot) _engine.Initialize(configuration);
        _runStatus.SetStopped(false);
        _runStatus.SetPaused(false);
        _hasStopped = false;
        _hasFaulted = false;
        _faultMessage = null;
        Progress = 0;
        IsFinalSnapshot = false;
        StatusMessage = "Run reset. It is ready to run again; prior results were cleared after confirmation.";
        RefreshFromEngine();
    }

    [RelayCommand]
    private void NavigateToSetup() => _navigation?.NavigateTo<SimulationSetupViewModel>();

    [RelayCommand]
    private void NavigateToResults() => _navigation?.NavigateTo<ResultsViewModel>();

    private bool CanRun() => !IsRunning && !_runStatus.IsActive && !_hasStopped && !_hasFaulted &&
        GetEngineState() is SimulationState.Initialized or SimulationState.Running;
    private bool CanStep() => !_hasFaulted && !_hasStopped && HasPreparedConfiguration &&
        ((!IsRunning && !_runStatus.IsActive && GetEngineState() is (SimulationState.Initialized or SimulationState.Running)) ||
         (IsRunning && IsPaused && !IsProcessingBatch));
    private bool CanPause() => IsRunning && !IsPaused && !_pauseRequested;
    private bool CanResume() => IsRunning && IsPaused;
    private bool CanStop() => IsRunning && !_stopRequested && !_runStatus.ShutdownStopRequested;
    private bool CanReset() => !IsRunning && !_runStatus.IsActive && HasPreparedConfiguration &&
        GetEngineState() is not (SimulationState.NotStarted or SimulationState.Initialized);

    private int ProcessEventBatch(int maximumEvents)
    {
        int processed = 0;
        while (processed < maximumEvents && !_stopRequested && !_pauseRequested && !_runStatus.ShutdownStopRequested &&
               GetEngineState() != SimulationState.Completed)
        {
            bool hasMore;
            lock (_runStatus.SyncRoot)
            {
                if (_stopRequested || _pauseRequested || _runStatus.ShutdownStopRequested || _engine.State == SimulationState.Completed)
                    break;
                hasMore = _engine.Step();
            }
            processed++;
            if (!hasMore) break;
        }
        return processed;
    }

    private async Task WaitForPacingAsync(TimeSpan delay)
    {
        using var cancellation = new CancellationTokenSource();
        _pacingDelayCancellation = cancellation;
        try
        {
            await _delayAsync(delay, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Pause, Stop, or application shutdown interrupts the wall-clock wait.
        }
        finally
        {
            if (ReferenceEquals(_pacingDelayCancellation, cancellation)) _pacingDelayCancellation = null;
        }
    }

    private static TimeSpan GetPacingDelay(SimulationExecutionSpeed speed) => speed switch
    {
        SimulationExecutionSpeed.Slow => TimeSpan.FromMilliseconds(1000),
        SimulationExecutionSpeed.Normal => TimeSpan.FromMilliseconds(250),
        _ => TimeSpan.Zero
    };

    public void RefreshFromEngine(SimulationStatistics? suppliedSnapshot = null)
    {
        DashboardLiveSnapshot live;
        lock (_runStatus.SyncRoot)
        {
            SimulationStatistics statistics = suppliedSnapshot ?? _engine.GetSnapshot();
            SimulationConfiguration? configuration = _engine.Configuration;
            bool showPriority = _engine.Configuration?.Discipline == SchedulingDiscipline.PreemptivePriority;
            IReadOnlyList<DashboardQueueCustomer> queue = _engine.CustomerQueue.GetQueuedCustomers()
                .Select(customer => new DashboardQueueCustomer(customer.Id, customer.Priority, showPriority)).ToArray();
            IReadOnlyList<DashboardServerStatus> servers = _engine.ServerPool.Servers.Select(server =>
                new DashboardServerStatus(server.Id, server.IsIdle ? "Idle" : "Busy",
                    server.CurrentCustomer?.Id, server.CurrentCustomer?.Priority, showPriority)).ToArray();
            IReadOnlyList<DashboardEventRow> events = _engine.FutureEventList.GetOrderedEvents().Take(15)
                .Select(evt => DashboardEventRow.From(evt, showPriority)).ToArray();
            live = new DashboardLiveSnapshot(_engine.State, _engine.TerminationReason, _engine.CurrentTime,
                _engine.FutureEventList.Count, configuration, statistics, queue, servers, events);
        }
        RefreshFromSnapshot(live);
    }

    private DashboardLiveSnapshot GetConsistentSnapshot()
    {
        lock (_runStatus.SyncRoot)
        {
            SimulationStatistics statistics = _engine.GetSnapshot();
            SimulationConfiguration? configuration = _engine.Configuration;
            bool showPriority = _engine.Configuration?.Discipline == SchedulingDiscipline.PreemptivePriority;
            IReadOnlyList<DashboardQueueCustomer> queue = _engine.CustomerQueue.GetQueuedCustomers()
                .Select(customer => new DashboardQueueCustomer(customer.Id, customer.Priority, showPriority)).ToArray();
            IReadOnlyList<DashboardServerStatus> servers = _engine.ServerPool.Servers.Select(server =>
                new DashboardServerStatus(server.Id, server.IsIdle ? "Idle" : "Busy",
                    server.CurrentCustomer?.Id, server.CurrentCustomer?.Priority, showPriority)).ToArray();
            IReadOnlyList<DashboardEventRow> events = _engine.FutureEventList.GetOrderedEvents().Take(15)
                .Select(evt => DashboardEventRow.From(evt, showPriority)).ToArray();
            return new DashboardLiveSnapshot(_engine.State, _engine.TerminationReason, _engine.CurrentTime,
                _engine.FutureEventList.Count, configuration, statistics, queue, servers, events);
        }
    }

    private void RefreshFromSnapshot(DashboardLiveSnapshot live)
    {
        SimulationStatistics snapshot = live.Statistics;
        SimulationConfiguration? config = live.Configuration;
        SimulationState = live.State;
        DisplayState = GetHumanState(live.State);
        CurrentClock = live.CurrentTime;
        TimeUnitLabel = config?.TimeUnitLabel ?? "simulation time units";
        ClockDisplay = $"{CurrentClock:F4} {TimeUnitLabel}";
        HasPreparedConfiguration = config is not null;
        HasProgressEndpoint = config?.MaxSimulationTime is > 0 || config?.MaxCustomers is > 0;
        ConfigurationSummary = FormatConfiguration(config);
        IsPriorityRun = config?.Discipline == SchedulingDiscipline.PreemptivePriority;
        if (config is null)
            StatusMessage = string.Empty;
        else if (live.State == SimulationState.Initialized && !_hasStopped && !_hasFaulted)
            StatusMessage = "Configuration ready. Run the simulation or step one event.";
        QueuedCustomersCount = live.Queue.Count;
        BusyServersCount = live.Servers.Count(server => server.StateLabel == "Busy");
        TotalServersCount = live.Servers.Count;
        FutureEventsCount = live.FutureEventCount;
        MaxObservedQueueLength = snapshot.MaxObservedQueueLength;
        CompletedCustomersCount = snapshot.CompletedCustomers;
        TotalArrivalsCount = snapshot.TotalArrivals;
        UnfinishedCustomersCount = Math.Max(0, snapshot.TotalArrivals - snapshot.CompletedCustomers);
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

        MeanWaitingDisplay = snapshot.CompletedCustomers > 0 ? F(snapshot.AverageWaitingTime) : "—";
        MeanTurnaroundDisplay = snapshot.CompletedCustomers > 0 ? F(snapshot.AverageTurnaroundTime) : "—";
        MeanResponseDisplay = snapshot.CompletedCustomers > 0 ? F(snapshot.AverageResponseTime) : "—";
        UtilizationDisplay = live.CurrentTime > 0 ? snapshot.OverallCapacityUtilization.ToString("P2") : "—";
        QueueLengthDisplay = live.CurrentTime > 0 ? F(snapshot.TimeWeightedAverageQueueLength) : "—";
        ThroughputDisplay = live.CurrentTime > 0 ? F(snapshot.Throughput) : "—";
        NumberInSystemDisplay = live.CurrentTime > 0 ? F(snapshot.TimeWeightedAverageNumberInSystem) : "—";
        InitialWaitingDisplay = snapshot.TotalArrivals > 0 ? snapshot.ProbabilityAnArrivalWaited.ToString("P1") : "—";
        AnyWaitingDisplay = snapshot.TotalArrivals > 0 ? snapshot.ProbabilityCustomerExperiencedAnyWaiting.ToString("P1") : "—";
        EmptySystemDisplay = live.CurrentTime > 0 ? snapshot.ProbabilitySystemEmpty.ToString("P2") : "—";
        AllBusyDisplay = live.CurrentTime > 0 ? snapshot.ProbabilityAllServersBusy.ToString("P2") : "—";
        InterarrivalDisplay = snapshot.TotalArrivals > 1 ? F(snapshot.AverageInterarrivalTime) : "—";
        ServiceRequirementDisplay = snapshot.TotalArrivals > 0 ? F(snapshot.AverageRequiredServiceDuration) : "—";
        ObservedBusyDisplay = live.CurrentTime > 0 ? F(snapshot.ObservedBusyTime) : "—";
        ObservedIdleDisplay = live.CurrentTime > 0 ? F(snapshot.ObservedIdleTime) : "—";
        PreemptionDisplay = snapshot.PreemptionCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        MaxQueueDisplay = snapshot.TotalArrivals > 0 ? snapshot.MaxObservedQueueLength.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";
        IsFinalSnapshot = _hasStopped || _hasFaulted || live.State == SimulationState.Completed;
        TerminationSummary = DescribeTermination(live);
        QueueCustomerSummary = live.Queue.Count == 0
            ? "No customers are waiting."
            : $"Waiting queue ({live.Queue.Count}): " + string.Join(", ", live.Queue.Take(8).Select(customer => $"C{customer.CustomerId}")) +
              (live.Queue.Count > 8 ? $" and {live.Queue.Count - 8} more" : string.Empty);

        WaitingCustomers.Clear();
        foreach (DashboardQueueCustomer customer in live.Queue.Take(8)) WaitingCustomers.Add(customer);
        ServerStatuses.Clear();
        foreach (DashboardServerStatus server in live.Servers) ServerStatuses.Add(server);
        OnPropertyChanged(nameof(QueueServerContentHeight));
        UpcomingEvents.Clear();
        foreach (DashboardEventRow evt in live.Events) UpcomingEvents.Add(evt);
        FutureEventsSummary = live.FutureEventCount == 0
            ? "No events are currently available in the Future Event List."
            : live.FutureEventCount > live.Events.Count
                ? $"Showing the next {live.Events.Count} of {live.FutureEventCount} events in engine order."
                : $"{live.FutureEventCount} events in engine order.";
        if (IsFinalSnapshot && live.FutureEventCount > 0)
            FutureEventsSummary = $"At termination, {live.FutureEventCount} future events remain unprocessed and will not be executed. {FutureEventsSummary}";
        OnPropertyChanged(nameof(ShowFutureEventsGrid));
        OnPropertyChanged(nameof(ShowFutureEventsEmptyState));
        OnPropertyChanged(nameof(ShowTerminationSummary));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(ShowProgressIndicator));
        OnPropertyChanged(nameof(ShowPrimaryResultsAction));
        OnPropertyChanged(nameof(ShowSecondaryResultsAction));
        UpdateProgress(live);
        RunToCompletionCommand.NotifyCanExecuteChanged();
        StepCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        NotifyActionVisibility();
    }

    private void UpdateProgress(DashboardLiveSnapshot live)
    {
        ProgressIsIndeterminate = false;
        if (live.Configuration is null)
        {
            Progress = 0;
            ProgressSummary = "Configure a simulation to view run progress.";
        }
        else if (live.State == SimulationState.Completed)
        {
            Progress = 1;
            ProgressSummary = "Run ended.";
        }
        else if (live.Configuration?.MaxSimulationTime is double horizon && horizon > 0)
        {
            Progress = Math.Clamp(live.CurrentTime / horizon, 0, 1);
            ProgressSummary = $"Simulation time {live.CurrentTime:G6} of {horizon:G6} {TimeUnitLabel}.";
        }
        else if (live.Configuration?.MaxCustomers is int maximum && maximum > 0)
        {
            Progress = Math.Clamp((double)live.Statistics.TotalArrivals / maximum, 0, 1);
            ProgressSummary = $"Customers admitted: {live.Statistics.TotalArrivals} of {maximum}; this is generation progress, not completion progress.";
        }
        else
        {
            Progress = 0;
            ProgressIsIndeterminate = IsRunning && !IsPaused;
            ProgressSummary = IsRunning ? "No fixed endpoint; processing the Future Event List." : "No fixed run endpoint.";
        }
    }

    private string GetHumanState(SimulationState state)
    {
        if (_hasFaulted) return "Faulted";
        if (_hasStopped) return IsRunning ? "Stopping after current event" : "Stopped with partial results";
        if (IsPaused) return "Paused";
        return state switch
        {
            SimulationState.NotStarted => "Not prepared",
            SimulationState.Initialized => "Ready",
            SimulationState.Running => IsRunning ? "Running" : "Ready to continue",
            SimulationState.Paused => "Paused",
            SimulationState.Completed => "Completed",
            _ => "Status unavailable"
        };
    }

    private string DescribeTermination(DashboardLiveSnapshot live)
    {
        if (live.Configuration is null) return string.Empty;
        int unfinished = Math.Max(0, live.Statistics.TotalArrivals - live.Statistics.CompletedCustomers);
        string cohort = $"{live.Statistics.CompletedCustomers} of {live.Statistics.TotalArrivals} admitted customers completed; {unfinished} unfinished.";
        if (_hasFaulted) return $"Faulted; last consistent snapshot retained. {_faultMessage}";
        if (_hasStopped) return $"Stopped by user at t={live.CurrentTime:F4} {TimeUnitLabel}; partial results retained. {cohort}";
        if (live.State != SimulationState.Completed) return string.Empty;
        return live.TerminationReason switch
        {
            SimulationTerminationReason.MaximumSimulationTimeReached => $"Time limit reached at t={live.CurrentTime:F4} {TimeUnitLabel}. {cohort}",
            SimulationTerminationReason.MaximumCustomersCompleted => $"Customer generation limit reached. {cohort}",
            SimulationTerminationReason.EventListExhausted when live.Configuration.ManualCustomers is not null => $"Supplied customer events exhausted. {cohort}",
            SimulationTerminationReason.EventListExhausted => $"No future events remain. {cohort}",
            _ => $"Run completed. {cohort}"
        };
    }

    private static string FormatConfiguration(SimulationConfiguration? config)
    {
        if (config is null) return "No simulation has been prepared.";
        string model = config.ManualCustomers is not null
            ? $"Manual dataset ({config.ManualCustomers.Customers.Count} supplied customers)"
            : config.ModelType switch
            {
                QueueingModelType.MM1 => "M/M/1",
                QueueingModelType.MG1 => "M/G/1",
                QueueingModelType.GG1 => "G/G/1",
                QueueingModelType.MMC => "M/M/C",
                QueueingModelType.MGC => "M/G/C",
                QueueingModelType.GGC => "G/G/C",
                _ => "Queueing model"
            };
        string discipline = config.Discipline == SchedulingDiscipline.PreemptivePriority
            ? "Preemptive priority, resume service" : "First come, first served";
        string serverCount = config.ServerCount == 1 ? "1 server" : $"{config.ServerCount} servers";
        return $"{model} · {discipline} · {serverCount} · {config.TimeUnitLabel}";
    }

    private static string F(double value) => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

    private SimulationState GetEngineState()
    {
        lock (_runStatus.SyncRoot) return _engine.State;
    }

    private void NotifyActionVisibility()
    {
        OnPropertyChanged(nameof(ShowConfigureAction));
        OnPropertyChanged(nameof(ShowRunAction));
        OnPropertyChanged(nameof(ShowStepAction));
        OnPropertyChanged(nameof(ShowPauseAction));
        OnPropertyChanged(nameof(ShowResumeAction));
        OnPropertyChanged(nameof(ShowStopAction));
        OnPropertyChanged(nameof(ShowResetAction));
        OnPropertyChanged(nameof(ShowResultsAction));
    }
}

public enum SimulationExecutionSpeed
{
    Slow,
    Normal,
    Fast
}

public sealed record DashboardServerStatus(int ServerId, string StateLabel, int? CustomerId, int? Priority, bool ShowPriority)
{
    public bool IsBusy => StateLabel == "Busy";
    public string StatusSummary => !IsBusy ? "Idle" :
        ShowPriority && Priority is int priority ? $"Busy · C{CustomerId} · P{priority}" : $"Busy · C{CustomerId}";
}
public sealed record DashboardQueueCustomer(int CustomerId, int Priority, bool ShowPriority)
{
    public string DisplayText => ShowPriority ? $"C{CustomerId} · P{Priority}" : $"C{CustomerId}";
}
public sealed record DashboardEventRow(long SequenceNumber, double ScheduledTime, string EventTypeLabel,
    int? CustomerId, int? ServerId, int? Priority)
{
    public static DashboardEventRow From(SimulationEvent simulationEvent, bool showPriority) => new(
        simulationEvent.SequenceNumber,
        simulationEvent.ScheduledTime,
        simulationEvent.EventType switch
        {
            SimulationEventType.Arrival => "Customer arrival",
            SimulationEventType.Departure => "Service completion",
            SimulationEventType.SimulationEnd => "Time limit",
            _ => "Simulation event"
        },
        simulationEvent.CustomerId,
        simulationEvent.ServerId,
        showPriority && simulationEvent.Priority > 0 ? simulationEvent.Priority : null);
}

internal sealed record DashboardLiveSnapshot(SimulationState State, SimulationTerminationReason TerminationReason,
    double CurrentTime, int FutureEventCount, SimulationConfiguration? Configuration, SimulationStatistics Statistics,
    IReadOnlyList<DashboardQueueCustomer> Queue, IReadOnlyList<DashboardServerStatus> Servers,
    IReadOnlyList<DashboardEventRow> Events);

