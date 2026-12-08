using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Desktop.Tests;

public sealed class LiveSimulationTests
{
    [Fact]
    public void NotPreparedStateHidesClockAndSpeedControlsButKeepsConfigureAction()
    {
        var dashboard = new DashboardViewModel(CreateEngine());

        Assert.False(dashboard.HasPreparedConfiguration);
        Assert.False(dashboard.ShowSimulationClock);
        Assert.False(dashboard.ShowSpeedSelector);
        Assert.True(dashboard.ShowConfigureAction);
    }

    [Fact]
    public void LifecycleCommandsAndMetricsDistinguishUnavailableFromObservedZero()
    {
        var engine = CreateEngine();
        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 2)]));
        var dashboard = new DashboardViewModel(engine);

        Assert.Equal("Ready", dashboard.DisplayState);
        Assert.True(dashboard.ShowSimulationClock);
        Assert.True(dashboard.ShowSpeedSelector);
        Assert.True(dashboard.RunToCompletionCommand.CanExecute(null));
        Assert.True(dashboard.StepCommand.CanExecute(null));
        Assert.False(dashboard.ResetCommand.CanExecute(null));
        Assert.Equal("—", dashboard.MeanWaitingDisplay);
        Assert.Equal("—", dashboard.UtilizationDisplay);

        dashboard.StepCommand.Execute(null);
        Assert.Single(engine.Trace);
        Assert.Equal(0, dashboard.CurrentClock);
        Assert.Equal("Busy", Assert.Single(dashboard.ServerStatuses).StateLabel);
        Assert.Equal("—", dashboard.MeanWaitingDisplay);

        dashboard.StepCommand.Execute(null);
        Assert.Equal(2, engine.Trace.Count);
        Assert.Equal(2, dashboard.CurrentClock);
        Assert.Equal("0.0000", dashboard.MeanWaitingDisplay);
        Assert.Equal("2.0000", dashboard.MeanTurnaroundDisplay);
        Assert.True(dashboard.ShowSimulationClock);
        Assert.False(dashboard.ShowSpeedSelector);
        Assert.Equal("100.00%", dashboard.UtilizationDisplay);
        Assert.Equal("0.0000", dashboard.QueueLengthDisplay);
        Assert.Equal("Completed", dashboard.DisplayState);
        Assert.Contains("supplied customer events exhausted", dashboard.TerminationSummary, StringComparison.OrdinalIgnoreCase);
        Assert.False(dashboard.RunToCompletionCommand.CanExecute(null));
        Assert.False(dashboard.StepCommand.CanExecute(null));
    }

    [Fact]
    public void SteppingCapturesActualQueueServersAndFelInEngineOrder()
    {
        var setup = new SimulationSetupViewModel(CreateEngine(), new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Priority preemption reference");
        setup.LoadExampleCommand.Execute(null);
        var engine = CreateEngine();
        engine.Initialize(setup.BuildConfiguration());
        var dashboard = new DashboardViewModel(engine);

        dashboard.StepCommand.Execute(null); // C1 arrives at t=0 and starts service.
        Assert.Single(engine.Trace);
        Assert.Equal((int?)1, Assert.Single(dashboard.ServerStatuses).CustomerId);
        Assert.Equal(0, dashboard.QueuedCustomersCount);
        Assert.Equal(engine.FutureEventList.GetOrderedEvents().Count, dashboard.FutureEventsCount);
        Assert.Equal(engine.FutureEventList.GetOrderedEvents().Take(15).Select(item => item.SequenceNumber),
            dashboard.UpcomingEvents.Select(item => item.SequenceNumber));

        dashboard.StepCommand.Execute(null); // C2 arrives at t=2 and preempts C1.
        Assert.Equal(2, engine.Trace.Count);
        Assert.Equal(2, dashboard.CurrentClock);
        Assert.Equal(1, dashboard.QueuedCustomersCount);
        Assert.Equal(1, Assert.Single(dashboard.WaitingCustomers).CustomerId);
        Assert.Equal("Busy", Assert.Single(dashboard.ServerStatuses).StateLabel);
        Assert.Equal("Busy · C2 · P2", Assert.Single(dashboard.ServerStatuses).StatusSummary);
        Assert.Equal("C1 · P3", Assert.Single(dashboard.WaitingCustomers).DisplayText);
    }

    [Fact]
    public async Task FullSpeedAndSingleEventExecutionProduceEquivalentPriorityResults()
    {
        SimulationConfiguration configuration = CreatePriorityConfiguration();
        var fullSpeedEngine = CreateEngine();
        fullSpeedEngine.Initialize(configuration);
        var fullSpeed = new DashboardViewModel(fullSpeedEngine)
        {
            SelectedExecutionSpeed = SimulationExecutionSpeed.Fast
        };
        fullSpeed.RunToCompletionCommand.Execute(null);
        await fullSpeed.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));

        var steppedEngine = CreateEngine();
        steppedEngine.Initialize(configuration);
        var stepped = new DashboardViewModel(steppedEngine);
        int steps = 0;
        while (stepped.StepCommand.CanExecute(null))
        {
            stepped.StepCommand.Execute(null);
            Assert.True(++steps < 100, "Manual priority reference should terminate in fewer than 100 events.");
        }

        SimulationStatistics full = fullSpeedEngine.GetSnapshot();
        SimulationStatistics oneAtATime = steppedEngine.GetSnapshot();
        Assert.Equal(15, full.TotalSimulationTime, 10);
        Assert.Equal(full.AverageWaitingTime, oneAtATime.AverageWaitingTime, 10);
        Assert.Equal(full.AverageTurnaroundTime, oneAtATime.AverageTurnaroundTime, 10);
        Assert.Equal(full.AverageResponseTime, oneAtATime.AverageResponseTime, 10);
        Assert.Equal(full.OverallCapacityUtilization, oneAtATime.OverallCapacityUtilization, 10);
        Assert.Equal(full.GanttSegments.Select(segment => (segment.CustomerId, segment.StartTime, segment.EndTime)),
            oneAtATime.GanttSegments.Select(segment => (segment.CustomerId, segment.StartTime, segment.EndTime)));
        Assert.Equal(full.PriorityStatistics, oneAtATime.PriorityStatistics);
        Assert.Equal(2.75, full.AverageWaitingTime, 10);
        Assert.Equal(6.5, full.AverageTurnaroundTime, 10);
        Assert.Equal(.25, full.AverageResponseTime, 10);
        Assert.Equal(11d / 15, full.TimeWeightedAverageQueueLength, 10);
        Assert.Equal(1, full.OverallCapacityUtilization, 10);
    }

    [Fact]
    public async Task SlowNormalFastAndManualStepPreservePriorityReferenceResults()
    {
        SimulationConfiguration configuration = CreatePriorityConfiguration();
        SimulationStatistics? expected = null;

        foreach (SimulationExecutionSpeed speed in Enum.GetValues<SimulationExecutionSpeed>())
        {
            var engine = CreateEngine();
            engine.Initialize(configuration);
            var observedDelays = new List<TimeSpan>();
            var dashboard = new DashboardViewModel(engine, delayAsync: (delay, _) =>
            {
                observedDelays.Add(delay);
                return Task.CompletedTask;
            }) { SelectedExecutionSpeed = speed };

            dashboard.RunToCompletionCommand.Execute(null);
            await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(5));
            SimulationStatistics result = engine.GetSnapshot();
            expected ??= result;
            AssertEquivalent(expected, result);

            if (speed == SimulationExecutionSpeed.Fast)
            {
                Assert.Empty(observedDelays);
            }
            else
            {
                TimeSpan interval = speed == SimulationExecutionSpeed.Slow
                    ? TimeSpan.FromMilliseconds(1000) : TimeSpan.FromMilliseconds(250);
                Assert.NotEmpty(observedDelays);
                Assert.All(observedDelays, delay => Assert.Equal(interval, delay));
            }
        }

        var steppedEngine = CreateEngine();
        steppedEngine.Initialize(configuration);
        var stepped = new DashboardViewModel(steppedEngine);
        while (stepped.StepCommand.CanExecute(null)) stepped.StepCommand.Execute(null);
        AssertEquivalent(expected!, steppedEngine.GetSnapshot());
    }

    [Fact]
    public async Task PacingDelayIsCancellableByPauseAndStopAndResumeDoesNotStartAnotherRun()
    {
        var engine = CreateEngine();
        engine.Initialize(LongStochasticConfiguration());
        var pacer = new ControlledPacer();
        var runStatus = new SimulationRunStatus();
        var dashboard = new DashboardViewModel(engine, runStatus, confirmReset: _ => true, delayAsync: pacer.DelayAsync);

        dashboard.RunToCompletionCommand.Execute(null);
        Task originalRun = dashboard.RunToCompletionCommand.ExecutionTask!;
        ControlledPacer.PendingDelay firstDelay = await pacer.NextDelayAsync();
        Assert.Equal(TimeSpan.FromMilliseconds(250), firstDelay.Duration);
        int traceBeforePause = engine.Trace.Count;
        double clockBeforePause = dashboard.CurrentClock;
        Assert.True(traceBeforePause > 0);
        Assert.False(dashboard.RunToCompletionCommand.CanExecute(null));
        Assert.False(dashboard.ResetCommand.CanExecute(null));

        var pauseReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dashboard.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DashboardViewModel.IsPaused) && dashboard.IsPaused)
                pauseReached.TrySetResult();
        };
        dashboard.PauseCommand.Execute(null);
        await pauseReached.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(dashboard.IsPaused);
        Assert.False(dashboard.IsProcessingBatch);
        Assert.Equal(traceBeforePause, engine.Trace.Count);
        Assert.Equal(clockBeforePause, dashboard.CurrentClock);
        Assert.True(dashboard.CanChangeExecutionSpeed);

        var results = new ResultsViewModel(engine, new CsvExportService(), runStatus);
        var analytics = new AnalyticsViewModel(engine, new SimulationVisualizationDataService(),
            new QueueingAnalysisService(), runStatus);
        Assert.Equal("Paused snapshot", results.RunStatusLabel);
        Assert.Equal(engine.GetSnapshot().TotalArrivals, results.Customers.Count);
        Assert.Equal(engine.GetSnapshot().TotalArrivals, analytics.TotalArrivals);
        Assert.Equal(engine.GetSnapshot().CompletedCustomers, analytics.CompletedCustomers);

        int traceBeforeStep = engine.Trace.Count;
        dashboard.StepCommand.Execute(null);
        Assert.Equal(traceBeforeStep + 1, engine.Trace.Count);
        Assert.True(dashboard.IsPaused);

        dashboard.SelectedExecutionSpeed = SimulationExecutionSpeed.Slow;
        Assert.True(dashboard.CanChangeExecutionSpeed);
        dashboard.ResumeCommand.Execute(null);
        Assert.Same(originalRun, dashboard.RunToCompletionCommand.ExecutionTask);
        ControlledPacer.PendingDelay resumedDelay = await pacer.NextDelayAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(engine.Trace.Count > traceBeforeStep);

        dashboard.StopCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(dashboard.IsRunning);
        Assert.Contains("partial", dashboard.TerminationSummary, StringComparison.OrdinalIgnoreCase);
        Assert.True(engine.GetSnapshot().TotalArrivals > 0);
        Assert.True(engine.GetSnapshot().CompletedCustomers < engine.GetSnapshot().TotalArrivals);
        Assert.True(dashboard.ResetCommand.CanExecute(null));
        Assert.False(dashboard.ShowSpeedSelector);
        Assert.True(dashboard.FutureEventsCount > 0);
        Assert.Contains("unprocessed", dashboard.FutureEventsSummary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("will not be executed", dashboard.FutureEventsSummary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(dashboard.FutureEventsCount, engine.FutureEventList.GetOrderedEvents().Count);
        dashboard.ResetCommand.Execute(null);
        Assert.Equal(SimulationState.Initialized, engine.State);
        Assert.Equal(0, engine.GetSnapshot().TotalArrivals);
        Assert.Equal(0, dashboard.CompletedCustomersCount);
        Assert.Equal(TimeSpan.FromMilliseconds(1000), resumedDelay.Duration);
    }

    [Fact]
    public async Task ShutdownStopInterruptsPacingDelayAndKeepsAConsistentSnapshot()
    {
        var engine = CreateEngine();
        engine.Initialize(LongStochasticConfiguration());
        var runStatus = new SimulationRunStatus();
        var pacer = new ControlledPacer();
        var dashboard = new DashboardViewModel(engine, runStatus, delayAsync: pacer.DelayAsync);
        dashboard.RunToCompletionCommand.Execute(null);
        _ = await pacer.NextDelayAsync();
        int traceCount = engine.Trace.Count;
        var results = new ResultsViewModel(engine, new CsvExportService(), runStatus);
        var analytics = new AnalyticsViewModel(engine, new SimulationVisualizationDataService(),
            new QueueingAnalysisService(), runStatus);
        Assert.Equal(engine.GetSnapshot().TotalArrivals, results.Customers.Count);
        Assert.Equal(engine.GetSnapshot().TotalArrivals, analytics.TotalArrivals);

        runStatus.RequestShutdownStop();
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(dashboard.IsRunning);
        Assert.Equal(traceCount, engine.Trace.Count);
        Assert.Contains("partial", dashboard.TerminationSummary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(engine.GetSnapshot().TotalArrivals, dashboard.TotalArrivalsCount);
    }

    [Fact]
    public async Task PausedRunCanStepExactlyOneEventAndCannotResetUntilQuiescentStop()
    {
        var engine = CreateEngine();
        engine.Initialize(LongStochasticConfiguration());
        var dashboard = new DashboardViewModel(engine, confirmReset: _ => true);
        var pauseReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dashboard.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DashboardViewModel.IsPaused) && dashboard.IsPaused)
                pauseReached.TrySetResult();
        };
        dashboard.RunToCompletionCommand.Execute(null);
        Assert.True(dashboard.IsRunning);
        Assert.False(dashboard.RunToCompletionCommand.CanExecute(null));

        dashboard.PauseCommand.Execute(null);
        await pauseReached.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(dashboard.IsPaused);
        Assert.True(dashboard.StepCommand.CanExecute(null));
        int traceCount = engine.Trace.Count;
        dashboard.StepCommand.Execute(null);
        Assert.Equal(traceCount + 1, engine.Trace.Count);
        Assert.True(dashboard.IsPaused);
        Assert.False(dashboard.ResetCommand.CanExecute(null));

        dashboard.ResumeCommand.Execute(null);
        Assert.True(dashboard.IsRunning);
        dashboard.StopCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(dashboard.IsRunning);
        Assert.Equal("Stopped with partial results", dashboard.DisplayState);
        Assert.Contains("Stopped by user", dashboard.TerminationSummary, StringComparison.OrdinalIgnoreCase);
        Assert.True(engine.GetSnapshot().TotalArrivals > 0);
        Assert.Equal(engine.GetSnapshot().TotalArrivals, dashboard.TotalArrivalsCount);
        Assert.Equal(engine.GetSnapshot().CompletedCustomers, dashboard.CompletedCustomersCount);
        Assert.True(dashboard.ResetCommand.CanExecute(null));
        dashboard.ResetCommand.Execute(null);
        Assert.Equal(SimulationState.Initialized, engine.State);
        Assert.Equal(0, engine.GetSnapshot().TotalArrivals);
        Assert.Equal(0, dashboard.CompletedCustomersCount);
    }

    [Fact]
    public void SharedRunStatusPreventsAnotherDashboardFromStartingOrMutatingEngine()
    {
        var engine = CreateEngine();
        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 2)]));
        var runStatus = new SimulationRunStatus();
        Assert.True(runStatus.TryBeginRun());
        var dashboard = new DashboardViewModel(engine, runStatus);

        Assert.False(dashboard.RunToCompletionCommand.CanExecute(null));
        Assert.False(dashboard.StepCommand.CanExecute(null));
        Assert.False(dashboard.ResetCommand.CanExecute(null));

        runStatus.SetActive(false);
        Assert.True(dashboard.RunToCompletionCommand.CanExecute(null));
        Assert.True(dashboard.StepCommand.CanExecute(null));
    }

    [Fact]
    public void PreparingFromSetupRefreshesAnAlreadyCreatedPersistentDashboard()
    {
        var engine = CreateEngine();
        var dashboard = new DashboardViewModel(engine);
        var navigation = new PersistentDashboardNavigation(dashboard);
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService(), navigation);

        setup.InitializeSimulationCommand.Execute(null);

        Assert.Same(dashboard, navigation.CurrentViewModel);
        Assert.True(dashboard.HasPreparedConfiguration);
        Assert.Equal("Ready", dashboard.DisplayState);
        Assert.Contains("M/M/1", dashboard.ConfigurationSummary);
        Assert.Equal(2, dashboard.FutureEventsCount);
        Assert.True(dashboard.ShowSimulationClock);
        Assert.True(dashboard.ShowSpeedSelector);
    }

    [Fact]
    public async Task HorizonTerminationNamesUnfinishedCustomersWithoutClaimingCompletion()
    {
        var engine = CreateEngine();
        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 10)], horizon: 5));
        var dashboard = new DashboardViewModel(engine);
        dashboard.RunToCompletionCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("Completed", dashboard.DisplayState);
        Assert.Contains("Time limit reached", dashboard.TerminationSummary);
        Assert.Contains("0 of 1 admitted customers completed; 1 unfinished", dashboard.TerminationSummary);
        Assert.DoesNotContain("all customers completed", dashboard.TerminationSummary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TwoServerOverviewShowsBusyIdleAndQueuedCustomerExactly()
    {
        var setup = new SimulationSetupViewModel(CreateEngine(), new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Two-server parallel example");
        setup.LoadExampleCommand.Execute(null);
        var engine = CreateEngine();
        engine.Initialize(setup.BuildConfiguration());
        var dashboard = new DashboardViewModel(engine);

        dashboard.StepCommand.Execute(null);
        dashboard.StepCommand.Execute(null);
        dashboard.StepCommand.Execute(null);

        Assert.Equal(2, dashboard.TotalServersCount);
        Assert.Equal(2, dashboard.BusyServersCount);
        Assert.Equal(new int?[] { 1, 2 }, dashboard.ServerStatuses.Select(server => server.CustomerId));
        Assert.Equal(1, dashboard.QueuedCustomersCount);
        Assert.Equal(3, Assert.Single(dashboard.WaitingCustomers).CustomerId);
        Assert.Equal(3, engine.CustomerQueue.Peek()!.Id);
        Assert.Equal("Busy · C1", dashboard.ServerStatuses[0].StatusSummary);
        Assert.Equal("C3", Assert.Single(dashboard.WaitingCustomers).DisplayText);
        Assert.Equal(84, dashboard.QueueServerContentHeight);
    }

    [Fact]
    public async Task SeededStochasticReferenceMatchesDashboardFastMode()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        engine.Initialize(setup.BuildConfiguration());
        var dashboard = new DashboardViewModel(engine, delayAsync: (_, _) => Task.CompletedTask)
        {
            SelectedExecutionSpeed = SimulationExecutionSpeed.Fast
        };

        dashboard.RunToCompletionCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(5));
        SimulationStatistics stats = engine.GetSnapshot();

        Assert.Equal(74, stats.TotalArrivals);
        Assert.Equal(72, stats.CompletedCustomers);
        Assert.Equal(2, stats.TotalArrivals - stats.CompletedCustomers);
        Assert.Equal(14.3628, stats.AverageWaitingTime, 4);
        Assert.Equal(24.5193, stats.AverageTurnaroundTime, 4);
        Assert.Equal(.7314022, stats.OverallCapacityUtilization, 6);
        Assert.InRange(stats.TimeWeightedAverageQueueLength, 1.0463234, 1.0463236);
    }

    [Fact]
    public async Task TwoServerCourseReferenceKeepsItsObservedResultsAndServerUsage()
    {
        var setup = new SimulationSetupViewModel(CreateEngine(), new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Two-server parallel example");
        setup.LoadExampleCommand.Execute(null);
        var engine = CreateEngine();
        engine.Initialize(setup.BuildConfiguration());
        var dashboard = new DashboardViewModel(engine, delayAsync: (_, _) => Task.CompletedTask)
        {
            SelectedExecutionSpeed = SimulationExecutionSpeed.Fast
        };

        dashboard.RunToCompletionCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(5));
        SimulationStatistics stats = engine.GetSnapshot();

        Assert.Equal(6, stats.TotalSimulationTime, 10);
        Assert.Equal(4, stats.CompletedCustomers);
        Assert.Equal(.5, stats.AverageWaitingTime, 10);
        Assert.Equal(3, stats.AverageTurnaroundTime, 10);
        Assert.Equal(5d / 6, stats.OverallCapacityUtilization, 10);
        Assert.Equal(1d / 3, stats.TimeWeightedAverageQueueLength, 10);
        Assert.Equal(new[] { 5d, 5d }, stats.ServerResults.Select(server => server.BusyTime));
        Assert.Equal(new[] { 1d, 1d }, stats.ServerResults.Select(server => server.IdleTime));
        Assert.Equal("Completed", dashboard.DisplayState);
    }

    [Fact]
    public void ResetDeclinedPreservesCurrentResultsAndEventSequence()
    {
        var engine = CreateEngine();
        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 2)]));
        var dashboard = new DashboardViewModel(engine, confirmReset: _ => false);
        dashboard.StepCommand.Execute(null);
        int traceCount = engine.Trace.Count;
        dashboard.ResetCommand.Execute(null);

        Assert.Equal(SimulationState.Running, engine.State);
        Assert.Equal(traceCount, engine.Trace.Count);
        Assert.Equal(1, dashboard.TotalArrivalsCount);
    }

    private static SimulationConfiguration CreatePriorityConfiguration()
    {
        var setup = new SimulationSetupViewModel(CreateEngine(), new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Priority preemption reference");
        setup.LoadExampleCommand.Execute(null);
        return setup.BuildConfiguration();
    }

    private static SimulationConfiguration ManualConfiguration(IReadOnlyList<ManualCustomerRecord> customers, double? horizon = null) => new()
    {
        ModelType = QueueingModelType.MM1,
        ServerCount = 1,
        Discipline = customers.Any(customer => customer.Priority > 0)
            ? SchedulingDiscipline.PreemptivePriority : SchedulingDiscipline.FirstComeFirstServed,
        MaxSimulationTime = horizon,
        ManualCustomers = new ManualCustomerDataset(customers),
        ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = .1 },
        ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = .125 }
    };

    private static SimulationConfiguration LongStochasticConfiguration() => new()
    {
        ModelType = QueueingModelType.MM1,
        ServerCount = 1,
        MaxSimulationTime = null,
        MaxCustomers = 1_000_000,
        FirstArrivalAtTimeZero = false,
        ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 10_000 },
        ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 10_000 }
    };

    private static DiscreteEventSimulationEngine CreateEngine() => new(
        new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());

    private static void AssertEquivalent(SimulationStatistics expected, SimulationStatistics actual)
    {
        Assert.Equal(expected.TotalSimulationTime, actual.TotalSimulationTime, 10);
        Assert.Equal(expected.TotalArrivals, actual.TotalArrivals);
        Assert.Equal(expected.CompletedCustomers, actual.CompletedCustomers);
        Assert.Equal(expected.AverageWaitingTime, actual.AverageWaitingTime, 10);
        Assert.Equal(expected.AverageTurnaroundTime, actual.AverageTurnaroundTime, 10);
        Assert.Equal(expected.AverageResponseTime, actual.AverageResponseTime, 10);
        Assert.Equal(expected.OverallCapacityUtilization, actual.OverallCapacityUtilization, 10);
        Assert.Equal(expected.TimeWeightedAverageQueueLength, actual.TimeWeightedAverageQueueLength, 10);
        Assert.Equal(expected.GanttSegments.Select(segment => (segment.CustomerId, segment.StartTime, segment.EndTime)),
            actual.GanttSegments.Select(segment => (segment.CustomerId, segment.StartTime, segment.EndTime)));
        Assert.Equal(expected.PriorityStatistics, actual.PriorityStatistics);
    }

    private sealed class ControlledPacer
    {
        private readonly System.Threading.Channels.Channel<PendingDelay> _pending =
            System.Threading.Channels.Channel.CreateUnbounded<PendingDelay>();

        public async Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken)
        {
            var pending = new PendingDelay(duration);
            await _pending.Writer.WriteAsync(pending, cancellationToken);
            await pending.Release.Task.WaitAsync(cancellationToken);
        }

        public ValueTask<PendingDelay> NextDelayAsync(CancellationToken cancellationToken = default) =>
            _pending.Reader.ReadAsync(cancellationToken);

        public sealed class PendingDelay(TimeSpan duration)
        {
            public TimeSpan Duration { get; } = duration;
            public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    private sealed class PersistentDashboardNavigation(DashboardViewModel dashboard) : INavigationService
    {
        public ObservableObject CurrentViewModel { get; private set; } = dashboard;
        public event Action? CurrentViewModelChanged;

        public void NavigateTo<TViewModel>() where TViewModel : ObservableObject
        {
            if (typeof(TViewModel) != typeof(DashboardViewModel))
                throw new InvalidOperationException($"Unexpected navigation target: {typeof(TViewModel).Name}");
            CurrentViewModel = dashboard;
            CurrentViewModelChanged?.Invoke();
        }
    }
}
