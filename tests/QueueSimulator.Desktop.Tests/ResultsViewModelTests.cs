using System.IO;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Desktop.Tests;

public sealed class ResultsViewModelTests
{
    [Fact]
    public void EmptyAndReadyConfigurationsDoNotPresentUnavailableMetricsAsZero()
    {
        var engine = CreateEngine();
        var empty = new ResultsViewModel(engine, new CsvExportService());

        Assert.False(empty.HasConfiguration);
        Assert.False(empty.HasObservations);
        Assert.Empty(empty.Summary);
        Assert.Equal("—", empty.WaitingDisplay);
        Assert.Equal("—", empty.TurnaroundDisplay);
        Assert.Equal("—", empty.QueueDisplay);
        Assert.Equal("—", empty.UtilizationDisplay);
        Assert.False(empty.ExportCustomersCommand.CanExecute(null));
        Assert.False(empty.ExportServersCommand.CanExecute(null));
        Assert.False(empty.ExportSummaryCommand.CanExecute(null));
        Assert.False(empty.ExportPrioritiesCommand.CanExecute(null));

        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 2)]));
        var ready = new ResultsViewModel(engine, new CsvExportService());
        Assert.True(ready.HasConfiguration);
        Assert.False(ready.HasObservations);
        Assert.Equal("Ready · no observations", ready.RunStatusLabel);
        Assert.Contains("Manual dataset", ready.RunConfigurationSummary);
        Assert.Contains("FCFS", ready.RunConfigurationSummary);
        Assert.Contains("1 server", ready.RunConfigurationSummary);
        Assert.Contains("simulation time units", ready.RunConfigurationSummary);
        Assert.Equal("—", ready.WaitingDisplay);
        Assert.False(ready.ExportCustomersCommand.CanExecute(null));
        Assert.False(ready.ExportServersCommand.CanExecute(null));
        Assert.False(ready.ExportSummaryCommand.CanExecute(null));
        Assert.False(ready.ExportPrioritiesCommand.CanExecute(null));

        engine.Step();
        var observed = new ResultsViewModel(engine, new CsvExportService());
        Assert.True(observed.HasObservations);
        Assert.True(observed.ExportCustomersCommand.CanExecute(null));
        Assert.True(observed.ExportServersCommand.CanExecute(null));
        Assert.True(observed.ExportSummaryCommand.CanExecute(null));
    }

    [Fact]
    public void TimeHorizonResultsKeepUnfinishedCustomerValuesUnavailable()
    {
        var engine = CreateEngine();
        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 10)], horizon: 5));
        engine.RunToCompletion();

        var results = new ResultsViewModel(engine, new CsvExportService());
        CustomerResult customer = Assert.Single(results.Customers);

        Assert.Equal("Time horizon reached", results.RunStatusLabel);
        Assert.Contains("1 admitted · 0 completed · 1 unfinished", results.ObservationSummary);
        Assert.Equal(CustomerStatus.InService, customer.Status);
        Assert.Null(customer.DepartureTime);
        Assert.Null(customer.WaitingTime);
        Assert.Null(customer.TurnaroundTime);
        Assert.Equal(0, customer.ResponseTime);
        Assert.Equal("—", results.WaitingDisplay);
        Assert.Equal("—", results.TurnaroundDisplay);
        Assert.Equal("10.0000", results.Summary.Single(row => row.Label == "Mean service requirement").Value);
    }

    [Fact]
    public void ObservedZeroMetricsRemainDistinctFromUnavailableMetrics()
    {
        var engine = CreateEngine();
        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 2)]));
        engine.RunToCompletion();

        var results = new ResultsViewModel(engine, new CsvExportService());

        Assert.Equal("0.0000", results.WaitingDisplay);
        Assert.Equal("0.0000", results.QueueDisplay);
        Assert.Equal("100.00%", results.UtilizationDisplay);
        Assert.Equal("2.0000", results.TurnaroundDisplay);
    }

    [Fact]
    public void PriorityResultsPreserveClassStatisticsAndSeparateResponseFromTotalWaiting()
    {
        var setup = new SimulationSetupViewModel(CreateEngine(), new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, item => item.Name == "Priority preemption reference");
        setup.LoadExampleCommand.Execute(null);
        var engine = CreateEngine();
        engine.Initialize(setup.BuildConfiguration());
        engine.RunToCompletion();

        var results = new ResultsViewModel(engine, new CsvExportService());

        Assert.True(results.IsPriorityRun);
        Assert.True(results.ExportPrioritiesCommand.CanExecute(null));
        Assert.Equal("2.7500", results.WaitingDisplay);
        Assert.Equal("6.5000", results.TurnaroundDisplay);
        Assert.Equal(new double?[] { .5, 3, 7 }, results.Priorities.Select(item => item.AverageWaitingTime));
        Assert.Equal(new double?[] { 2, 7, 15 }, results.Priorities.Select(item => item.AverageTurnaroundTime));
        Assert.Equal(new double?[] { 1.5, 4, 8 }, results.Priorities.OrderBy(item => item.Priority)
            .Select(item => item.AverageRequiredServiceDuration));
        Assert.Equal("25.00 %", results.Summary.Single(row => row.Label == "Initial waiting probability").Value);
        Assert.Equal("75.00 %", results.Summary.Single(row => row.Label == "Any waiting probability").Value);
        string path = Path.GetTempFileName();
        try
        {
            new CsvExportService().ExportPriorities(path, results.Priorities, results.TimeUnit);
            Assert.Contains("Mean service requirement", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
        Assert.Equal(new[] { 0, 1, 1 }, results.Priorities.Select(item => item.TotalPreemptions));
        CustomerResult interrupted = Assert.Single(results.Customers, item => item.Id == 1);
        Assert.Equal(7, interrupted.WaitingTime);
        Assert.Equal(0, interrupted.ResponseTime);
    }

    [Fact]
    public void SeededDefaultMmcResultsPreserveUnfinishedCustomersAndReferenceMetrics()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        engine.Initialize(setup.BuildConfiguration());
        engine.RunToCompletion();

        var results = new ResultsViewModel(engine, new CsvExportService());

        Assert.Equal("Time horizon reached", results.RunStatusLabel);
        Assert.Contains("74 admitted · 72 completed · 2 unfinished", results.ObservationSummary);
        Assert.Equal(74, results.Customers.Count);
        Assert.Equal(72, results.Customers.Count(customer => customer.Status == CustomerStatus.Completed));
        Assert.Equal(2, results.Customers.Count(customer => customer.Status != CustomerStatus.Completed));
        Assert.All(results.Customers.Where(customer => customer.Status != CustomerStatus.Completed),
            customer => Assert.Null(customer.DepartureTime));
        Assert.Equal("14.3628", results.WaitingDisplay);
        Assert.Equal("24.5193", results.TurnaroundDisplay);
        Assert.Equal("73.14%", results.UtilizationDisplay);
        Assert.Equal("1.0463", results.QueueDisplay);
    }

    [Fact]
    public void TwoServerResultsPreservePerServerObservationValues()
    {
        var setup = new SimulationSetupViewModel(CreateEngine(), new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, item => item.Name == "Two-server parallel example");
        setup.LoadExampleCommand.Execute(null);
        var engine = CreateEngine();
        engine.Initialize(setup.BuildConfiguration());
        engine.RunToCompletion();

        var results = new ResultsViewModel(engine, new CsvExportService());

        Assert.Equal("0.5000", results.WaitingDisplay);
        Assert.Equal("3.0000", results.TurnaroundDisplay);
        Assert.Equal("0.3333", results.QueueDisplay);
        Assert.Equal("83.33%", results.UtilizationDisplay);
        Assert.Equal(new[] { 5d, 5d }, results.Servers.Select(server => server.BusyTime));
        Assert.Equal(new[] { 1d, 1d }, results.Servers.Select(server => server.IdleTime));
        Assert.All(results.Servers, server => Assert.Equal(5d / 6, server.Utilization, 10));
        Assert.All(results.Servers, server => Assert.False(server.IsBusyAtObservationEnd));
        Assert.False(results.IsPriorityRun);
        Assert.False(results.ExportPrioritiesCommand.CanExecute(null));
    }

    [Fact]
    public async Task StoppedPartialResultsUseOneConsistentSnapshotAndDescribeLifecycle()
    {
        var engine = CreateEngine();
        engine.Initialize(ManualConfiguration([new ManualCustomerRecord(1, 0, 10)], horizon: 20));
        var runStatus = new SimulationRunStatus();
        var delayStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var dashboard = new DashboardViewModel(engine, runStatus, delayAsync: async (_, token) =>
        {
            delayStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        });

        dashboard.RunToCompletionCommand.Execute(null);
        await delayStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        dashboard.StopCommand.Execute(null);
        await dashboard.RunToCompletionCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(5));

        var results = new ResultsViewModel(engine, new CsvExportService(), runStatus);
        Assert.Equal("Stopped with partial results", results.RunStatusLabel);
        Assert.Single(results.Customers);
        Assert.Single(results.Servers);
        Assert.Equal(1, results.Customers.Single().Id);
        Assert.Equal(1, engine.GetSnapshot().TotalArrivals);
        Assert.Equal(0, engine.GetSnapshot().CompletedCustomers);
        Assert.Contains("1 admitted", results.ObservationSummary);
        Assert.Contains("0 completed", results.ObservationSummary);
        Assert.Contains("1 unfinished", results.ObservationSummary);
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

    private static DiscreteEventSimulationEngine CreateEngine() => new(
        new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
}
