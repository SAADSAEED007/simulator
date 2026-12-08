using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Desktop.Tests;

public sealed class SetupViewModelTests
{
    [Fact]
    public void ModelAndDistributionChoicesRespectKendallConstraints()
    {
        var setup = CreateSetup();

        Assert.Equal(6, setup.AvailableModels.Count);
        Assert.Equal([DistributionType.Exponential], setup.ArrivalDistributionEditor.AvailableDistributions);

        setup.SelectedModelType = QueueingModelType.GG1;
        Assert.Contains(DistributionType.Empirical, setup.ArrivalDistributionEditor.AvailableDistributions);
        Assert.Contains(DistributionType.Poisson, setup.ArrivalDistributionEditor.AvailableDistributions);
        Assert.DoesNotContain(DistributionType.Poisson, setup.ServiceDistributionEditor.AvailableDistributions);
        Assert.Contains(DistributionType.Empirical, setup.ServiceDistributionEditor.AvailableDistributions);

        setup.SelectedModelType = QueueingModelType.MG1;
        Assert.Equal([DistributionType.Exponential], setup.ArrivalDistributionEditor.AvailableDistributions);
        Assert.Contains(DistributionType.Gamma, setup.ServiceDistributionEditor.AvailableDistributions);

        setup.SelectedModelType = QueueingModelType.MGC;
        setup.ServerCount = 3;
        Assert.Equal([DistributionType.Exponential], setup.ArrivalDistributionEditor.AvailableDistributions);
        Assert.Contains(DistributionType.Gamma, setup.ServiceDistributionEditor.AvailableDistributions);

        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;
        setup.ServiceDistributionEditor.DistributionType = DistributionType.Gamma;
        Assert.Contains(DistributionType.Gamma, setup.ServiceDistributionEditor.AvailableDistributions);
        Assert.True(setup.IsConfigurationValid);
        SimulationConfiguration priorityMgc = setup.BuildConfiguration();
        Assert.Equal(3, priorityMgc.ServerCount);
        Assert.Equal(DistributionType.Gamma, priorityMgc.ServiceDistribution.DistributionType);
        Assert.Contains("only for M/M/1", setup.ModelInstruction);
    }

    [Fact]
    public void DiscretePoissonIsAnArrivalOnlyGeneralModelOptionAndUnitConversionPreservesPhysicalMoments()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.SelectedModelType = QueueingModelType.GG1;
        DistributionEditorViewModel arrival = setup.ArrivalDistributionEditor;
        arrival.DistributionType = DistributionType.Poisson;
        arrival.PoissonLambda = 1.8;

        Assert.Contains(DistributionType.Poisson, arrival.AvailableDistributions);
        Assert.DoesNotContain(DistributionType.Poisson, setup.ServiceDistributionEditor.AvailableDistributions);
        Assert.Equal("Poisson (discrete interarrival)", arrival.DistributionOptions
            .Single(option => option.Type == DistributionType.Poisson).DisplayName);
        Assert.Equal(1.8, arrival.Build().PoissonLambda);
        Assert.Equal(1, arrival.Build().PoissonTimeStep);

        setup.SelectedTimeUnit = Assert.Single(setup.TimeUnits, unit => unit.Name == "Hours");
        DistributionConfiguration hours = arrival.Build();
        Assert.Equal(1.8, hours.PoissonLambda);
        Assert.Equal(1.0 / 60, hours.PoissonTimeStep, 12);
        Assert.Equal(1.8 / 60, hours.PoissonLambda * hours.PoissonTimeStep, 12);

        setup.SelectedTimeUnit = Assert.Single(setup.TimeUnits, unit => unit.Name == "Seconds");
        DistributionConfiguration seconds = arrival.Build();
        Assert.Equal(1.8, seconds.PoissonLambda);
        Assert.Equal(60, seconds.PoissonTimeStep, 10);
        Assert.Equal(1.8 * 60, seconds.PoissonLambda * seconds.PoissonTimeStep, 10);

        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;
        Assert.Contains(DistributionType.Poisson, arrival.AvailableDistributions);
        Assert.True(setup.IsConfigurationValid, setup.ValidationMessage);

        setup.SelectedModelType = QueueingModelType.MG1;
        Assert.DoesNotContain(DistributionType.Poisson, arrival.AvailableDistributions);
        Assert.Equal(DistributionType.Exponential, arrival.DistributionType);
    }

    [Fact]
    public void ChangingTimeUnitPreservesPhysicalExponentialAndDurationValues()
    {
        var setup = CreateSetup();
        setup.ArrivalDistributionEditor.Rate = 2; // per minute
        setup.ServiceDistributionEditor.Mean = 3; // minutes
        setup.MaxSimulationTime = 120; // minutes

        setup.SelectedTimeUnit = Assert.Single(setup.TimeUnits, unit => unit.Name == "Hours");

        Assert.Equal(120, setup.ArrivalDistributionEditor.Rate, 10); // two per minute is 120 per hour
        Assert.Equal(0.05, setup.ServiceDistributionEditor.Mean, 10);
        Assert.Equal(2, setup.MaxSimulationTime, 10);
        Assert.Equal("Hours", setup.BuildConfiguration().TimeUnitLabel);
    }

    [Fact]
    public void ExplicitManualExampleRunsOnlySuppliedCustomers()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Two-server parallel example");
        setup.LoadExampleCommand.Execute(null);

        SimulationConfiguration config = setup.BuildConfiguration();
        Assert.Equal(4, config.ManualCustomers!.Customers.Count);
        engine.Initialize(config);
        while (engine.Step()) { }

        SimulationStatistics result = engine.GetSnapshot();
        Assert.Equal(4, result.TotalArrivals);
        Assert.Equal(4, result.CompletedCustomers);
        Assert.Equal(4, result.CustomerResults.Count);
    }

    [Fact]
    public void ManualRowsRetainStableSimultaneousArrivalOrderAndValidateBeforeBuilding()
    {
        var setup = CreateSetup();
        setup.UseManualDataset = true;
        setup.ManualCustomers.Add(new ManualCustomerInputRow(20, 0, 1));
        setup.ManualCustomers.Add(new ManualCustomerInputRow(10, 0, 1));

        SimulationConfiguration config = setup.BuildConfiguration();
        Assert.Equal([20, 10], config.ManualCustomers!.Customers.Select(customer => customer.Id));

        setup.ManualCustomers[1].Id = 20;
        setup.ValidateConfigurationCommand.Execute(null);
        Assert.False(setup.IsConfigurationValid);
        Assert.NotEmpty(setup.ValidationMessage);
    }

    [Fact]
    public void PriorityReferenceExampleProducesExpectedResultsAndGanttSegments()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Priority preemption reference");
        setup.LoadExampleCommand.Execute(null);
        engine.Initialize(setup.BuildConfiguration());

        SimulationStatistics result = engine.RunToCompletion();

        Assert.Equal(15, result.TotalSimulationTime, 10);
        Assert.Equal(2.75, result.AverageWaitingTime, 10);
        Assert.Equal(6.5, result.AverageTurnaroundTime, 10);
        Assert.Equal(.25, result.AverageResponseTime, 10);
        Assert.Equal(3.75, result.AverageRequiredServiceDuration, 10);
        Assert.Equal(11d / 15, result.TimeWeightedAverageQueueLength, 10);
        Assert.Equal(new[] { (1, 0d, 2d), (2, 2d, 3d), (3, 3d, 5d), (4, 5d, 6d), (2, 6d, 9d), (1, 9d, 15d) },
            result.GanttSegments.Select(segment => (segment.CustomerId, segment.StartTime, segment.EndTime)));
        Assert.Equal(.5, Assert.Single(result.PriorityStatistics, item => item.Priority == 1).AverageWaitingTime!.Value, 10);
        Assert.Equal(2, Assert.Single(result.PriorityStatistics, item => item.Priority == 1).AverageTurnaroundTime!.Value, 10);
        Assert.Equal(3, Assert.Single(result.PriorityStatistics, item => item.Priority == 2).AverageWaitingTime!.Value, 10);
        Assert.Equal(7, Assert.Single(result.PriorityStatistics, item => item.Priority == 2).AverageTurnaroundTime!.Value, 10);
        Assert.Equal(7, Assert.Single(result.PriorityStatistics, item => item.Priority == 3).AverageWaitingTime!.Value, 10);
        Assert.Equal(15, Assert.Single(result.PriorityStatistics, item => item.Priority == 3).AverageTurnaroundTime!.Value, 10);
    }

    [Fact]
    public void ManualModeDisablesDefaultHorizonButPreservesExplicitHorizonChoice()
    {
        var automatic = CreateSetup();
        automatic.UseManualDataset = true;
        Assert.False(automatic.UseTimeHorizon);

        var explicitChoice = CreateSetup();
        explicitChoice.UseTimeHorizon = false;
        explicitChoice.UseTimeHorizon = true;
        explicitChoice.UseManualDataset = true;
        Assert.True(explicitChoice.UseTimeHorizon);
    }

    [Fact]
    public void ExponentialMeanEntryAndUnitConversionKeepRateCanonical()
    {
        var setup = CreateSetup();
        Assert.Equal(.1, setup.ArrivalDistributionEditor.Rate, 10);
        Assert.Equal(.125, setup.ServiceDistributionEditor.Rate, 10);
        Assert.Equal(10, setup.ArrivalDistributionEditor.ExponentialMean, 10);
        setup.ArrivalDistributionEditor.ExponentialMean = 20;
        Assert.Equal(.05, setup.ArrivalDistributionEditor.Rate, 10);
    }

    [Fact]
    public void SwitchingInputModesPreservesIndependentDistributionAndManualInputs()
    {
        var setup = CreateSetup();
        var customer = new ManualCustomerInputRow(7, 12, 3, 2);
        setup.ManualCustomers.Add(customer);
        setup.ArrivalDistributionEditor.ExponentialMean = 14;

        setup.UseManualDataset = true;
        Assert.Same(customer, Assert.Single(setup.ManualCustomers));
        Assert.Equal(1d / 14, setup.ArrivalDistributionEditor.Rate, 10);
        setup.UseManualDataset = false;

        Assert.True(setup.UseTimeHorizon);
        Assert.Same(customer, Assert.Single(setup.ManualCustomers));
        Assert.Equal(1d / 14, setup.ArrivalDistributionEditor.Rate, 10);
        Assert.Null(setup.BuildConfiguration().ManualCustomers);
    }

    [Fact]
    public void SwitchingExponentialEntryModeDoesNotChangeCanonicalRateOrMean()
    {
        var editor = new DistributionEditorViewModel("Arrival", .1, isArrivalDistribution: true);

        editor.ExponentialInputIsRate = true;
        Assert.Equal(.1, editor.Rate, 10);
        Assert.Equal(10, editor.ExponentialMean, 10);
        editor.Rate = .2;
        editor.ExponentialInputIsMean = true;
        Assert.Equal(.2, editor.Rate, 10);
        Assert.Equal(5, editor.ExponentialMean, 10);
        Assert.Contains("λ", editor.ExponentialRateLabel);
        Assert.Contains("interarrival", editor.MeanInputLabel, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true, true, "0")]
    [InlineData(true, true, "-1")]
    [InlineData(true, true, "")]
    [InlineData(true, true, "abc")]
    [InlineData(true, true, "NaN")]
    [InlineData(true, true, "Infinity")]
    [InlineData(true, true, "-Infinity")]
    [InlineData(false, true, "0")]
    [InlineData(false, true, "-1")]
    [InlineData(false, true, "")]
    [InlineData(false, true, "abc")]
    [InlineData(false, true, "NaN")]
    [InlineData(false, true, "Infinity")]
    [InlineData(false, true, "-Infinity")]
    [InlineData(true, false, "0")]
    [InlineData(true, false, "-1")]
    [InlineData(true, false, "")]
    [InlineData(true, false, "abc")]
    [InlineData(true, false, "NaN")]
    [InlineData(true, false, "Infinity")]
    [InlineData(true, false, "-Infinity")]
    [InlineData(false, false, "0")]
    [InlineData(false, false, "-1")]
    [InlineData(false, false, "")]
    [InlineData(false, false, "abc")]
    [InlineData(false, false, "NaN")]
    [InlineData(false, false, "Infinity")]
    [InlineData(false, false, "-Infinity")]
    public void ExponentialEditorsRejectInvalidMeanAndRateTextAndRecover(bool isArrival, bool useMean, string invalidText)
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        DistributionEditorViewModel editor = isArrival ? setup.ArrivalDistributionEditor : setup.ServiceDistributionEditor;
        editor.ExponentialInputIsMean = useMean;
        string expectedParameter = useMean
            ? (isArrival ? "Mean interarrival time" : "Mean service time")
            : (isArrival ? "Arrival rate λ" : "Service rate μ");

        if (useMean) editor.ExponentialMeanInputText = invalidText;
        else editor.ExponentialRateInputText = invalidText;

        Assert.Equal(invalidText, useMean ? editor.ExponentialMeanInputText : editor.ExponentialRateInputText);
        Assert.Contains(expectedParameter, editor.ExponentialInputValidationMessage);
        Assert.Contains("unavailable", editor.ExponentialRateDescription, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NaN", editor.ExponentialRateDescription, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Infinity", editor.ExponentialRateDescription, StringComparison.OrdinalIgnoreCase);
        Assert.False(setup.IsConfigurationValid);

        setup.InitializeSimulationCommand.Execute(null);

        Assert.Equal(SimulationState.NotStarted, engine.State);
        Assert.Throws<ArgumentException>(() => setup.BuildConfiguration());

        if (useMean) editor.ExponentialMeanInputText = "10";
        else editor.ExponentialRateInputText = "0.1";

        Assert.True(setup.IsConfigurationValid);
        Assert.Empty(editor.ExponentialInputValidationMessage);
        Assert.Equal(.1, editor.Rate, 10);
        Assert.Equal(10, editor.ExponentialMean, 10);
        Assert.DoesNotContain("unavailable", editor.ExponentialRateDescription, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UniformDistributionStillAcceptsZeroAsMinimum()
    {
        var setup = CreateSetup();
        setup.SelectedModelType = QueueingModelType.GG1;
        setup.ArrivalDistributionEditor.DistributionType = DistributionType.Uniform;
        setup.ArrivalDistributionEditor.Minimum = 0;
        setup.ArrivalDistributionEditor.Maximum = 2;
        setup.ServiceDistributionEditor.DistributionType = DistributionType.Uniform;
        setup.ServiceDistributionEditor.Minimum = 0;
        setup.ServiceDistributionEditor.Maximum = 3;

        Assert.True(setup.IsConfigurationValid);
        Assert.Equal(0, setup.BuildConfiguration().ArrivalDistribution.Minimum);
        Assert.Equal(0, setup.BuildConfiguration().ServiceDistribution.Minimum);
    }

    [Fact]
    public void InvalidDistributionCannotInitializeAndCorrectingItClearsStaleFeedback()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.ArrivalDistributionEditor.ExponentialMean = 0;

        setup.InitializeSimulationCommand.Execute(null);

        Assert.Equal(SimulationState.NotStarted, engine.State);
        Assert.False(setup.IsConfigurationValid);
        Assert.Contains("Needs attention", setup.ActionFeedbackText, StringComparison.OrdinalIgnoreCase);

        setup.ArrivalDistributionEditor.ExponentialMean = 10;
        Assert.True(setup.IsConfigurationValid);
        Assert.DoesNotContain("Needs attention", setup.ActionFeedbackText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StochasticPriorityWeightsRemainVisibleAndPartOfConfiguration()
    {
        var setup = CreateSetup();
        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;

        Assert.True(setup.ShowStochasticPriorityInputs);
        Assert.False(setup.ShowManualPriorityGuidance);
        setup.Priority1Probability = .2;
        setup.Priority2Probability = .3;
        setup.Priority3Probability = .5;
        Assert.Equal(.2, setup.BuildConfiguration().PriorityProbabilities[1], 10);
    }

    [Fact]
    public void ActiveBackgroundRunPreventsReinitialization()
    {
        var engine = CreateEngine();
        var status = new SimulationRunStatus();
        status.SetActive(true);
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService(), runStatus: status);

        setup.InitializeSimulationCommand.Execute(null);

        Assert.Equal(SimulationState.NotStarted, engine.State);
        Assert.Contains("actively running", setup.ValidationMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReplacingExistingRunRequiresConfirmation()
    {
        var engine = CreateEngine();
        var previous = new SimulationConfiguration();
        engine.Initialize(previous);
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService(), confirmReplacement: _ => false);

        setup.InitializeSimulationCommand.Execute(null);

        Assert.Same(previous, engine.Configuration);
        Assert.Contains("cancelled", setup.ValidationMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PreparingConfigurationNavigatesToLiveSimulation()
    {
        var engine = CreateEngine();
        var navigation = new SetupNavigationService(engine);
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService(), navigation);

        setup.InitializeSimulationCommand.Execute(null);

        Assert.Equal(SimulationState.Initialized, engine.State);
        Assert.IsType<DashboardViewModel>(navigation.CurrentViewModel);
    }

    private static SimulationSetupViewModel CreateSetup() =>
        new(CreateEngine(), new QueueingAnalysisService());

    private static ISimulationEngine CreateEngine() => new DiscreteEventSimulationEngine(
        new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());

    private sealed class SetupNavigationService(ISimulationEngine engine) : INavigationService
    {
        public ObservableObject CurrentViewModel { get; private set; } = null!;
        public event Action? CurrentViewModelChanged;

        public void NavigateTo<TViewModel>() where TViewModel : ObservableObject
        {
            CurrentViewModel = typeof(TViewModel) == typeof(DashboardViewModel)
                ? new DashboardViewModel(engine)
                : throw new InvalidOperationException($"Unexpected route: {typeof(TViewModel).Name}");
            CurrentViewModelChanged?.Invoke();
        }
    }
}

public sealed class DistributionAndExportTests
{
    [Fact]
    public void ManualCustomerCsvImportParserReadsHeaderRowsAndPrioritiesInOrder()
    {
        ManualCustomerInputRow[] rows = SimulationSetupViewModel.ParseManualCustomerCsv(
            ["CustomerId,ArrivalTime,RequiredService,Priority", "4,0.5,3.25,2", "2,1,1,1"]).ToArray();

        Assert.Equal([4, 2], rows.Select(row => row.Id));
        Assert.Equal([.5, 1d], rows.Select(row => row.ArrivalTime));
        Assert.Equal([3.25, 1d], rows.Select(row => row.ServiceDuration));
        Assert.Equal([2, 1], rows.Select(row => row.Priority));
    }

    [Fact]
    public void EmpiricalDistributionEditorParsesAndValidatesObservations()
    {
        var editor = new DistributionEditorViewModel("Service")
        {
            DistributionType = DistributionType.Empirical,
            ObservationsText = "0.25, 1.5; 2.75"
        };

        Assert.Equal([0.25, 1.5, 2.75], editor.Build().Observations);
        editor.ObservationsText = "1, nope";
        Assert.Throws<FormatException>(() => editor.Build());
    }

    [Fact]
    public void ServerCsvUsesInvariantNumbersAndIncludesUnits()
    {
        var export = new CsvExportService();
        string path = Path.Combine(Path.GetTempPath(), $"queuesim-{Guid.NewGuid():N}.csv");
        try
        {
            export.ExportServers(path, [new ServerResult(1, 2, 1.25, 2.75, 0.3125, [], false)], "hours");
            string[] rows = File.ReadAllLines(path);
            Assert.Contains("Busy time (hours)", rows[0]);
            Assert.Contains(",1.25,2.75,0.3125,False", rows[1]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

public sealed class DashboardControlTests
{
    [Fact]
    public async Task RunCanPauseResumeStopAndResetWithoutExecutingWholeRunOnCaller()
    {
        var engine = new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(new SimulationConfiguration
        {
            MaxSimulationTime = null,
            MaxCustomers = 1_000_000,
            FirstArrivalAtTimeZero = false,
            ArrivalDistribution = new DistributionConfiguration
            {
                DistributionType = DistributionType.Exponential,
                Rate = 10_000
            },
            ServiceDistribution = new DistributionConfiguration
            {
                DistributionType = DistributionType.Exponential,
                Rate = 10_000
            }
        });
        var dashboard = new DashboardViewModel(engine, confirmReset: _ => true);

        var pauseReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dashboard.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DashboardViewModel.IsPaused) && dashboard.IsPaused)
                pauseReached.TrySetResult();
        };
        dashboard.RunToCompletionCommand.Execute(null);
        Assert.True(dashboard.IsRunning);
        dashboard.PauseCommand.Execute(null);
        await pauseReached.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(dashboard.IsPaused);
        Assert.True(dashboard.IsRunning);
        Assert.NotEqual(SimulationState.Completed, engine.State);

        dashboard.ResumeCommand.Execute(null);
        Assert.False(dashboard.IsPaused);
        dashboard.StopCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(dashboard.IsRunning);
        Assert.Contains("partial", dashboard.TerminationSummary, StringComparison.OrdinalIgnoreCase);
        Assert.True(engine.GetSnapshot().TotalArrivals < 1_000_000);

        dashboard.ResetCommand.Execute(null);
        Assert.Equal(SimulationState.Initialized, engine.State);
        Assert.Equal(0, engine.GetSnapshot().TotalArrivals);
        Assert.Equal(0, dashboard.CompletedCustomersCount);
    }
}
