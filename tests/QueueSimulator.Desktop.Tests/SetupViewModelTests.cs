using System.IO;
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
        Assert.Contains(DistributionType.Empirical, setup.ServiceDistributionEditor.AvailableDistributions);

        setup.SelectedModelType = QueueingModelType.MG1;
        Assert.Equal([DistributionType.Exponential], setup.ArrivalDistributionEditor.AvailableDistributions);
        Assert.Contains(DistributionType.Gamma, setup.ServiceDistributionEditor.AvailableDistributions);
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

    private static SimulationSetupViewModel CreateSetup() =>
        new(CreateEngine(), new QueueingAnalysisService());

    private static ISimulationEngine CreateEngine() => new DiscreteEventSimulationEngine(
        new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
}

public sealed class DistributionAndExportTests
{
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
        var dashboard = new DashboardViewModel(engine);

        dashboard.RunToCompletionCommand.Execute(null);
        Assert.True(dashboard.IsRunning);
        dashboard.PauseCommand.Execute(null);
        Assert.True(dashboard.IsPaused);
        await Task.Delay(80);
        Assert.True(dashboard.IsRunning);
        Assert.NotEqual(SimulationState.Completed, engine.State);

        dashboard.ResumeCommand.Execute(null);
        Assert.False(dashboard.IsPaused);
        dashboard.StopCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(dashboard.IsRunning);
        Assert.Contains("partial", dashboard.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(engine.GetSnapshot().TotalArrivals < 1_000_000);

        dashboard.ResetCommand.Execute(null);
        Assert.Equal(SimulationState.Initialized, engine.State);
        Assert.Equal(0, engine.GetSnapshot().TotalArrivals);
        Assert.Equal(0, dashboard.CompletedCustomersCount);
    }
}
