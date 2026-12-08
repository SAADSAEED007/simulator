using LiveChartsCore.SkiaSharpView;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Desktop.Tests;

public sealed class AnalyticsChartsPhase51Tests
{
    [Fact]
    public void EmptyAnalyticsState_HidesCustomerChartsAndShowsEmptyMessages()
    {
        ISimulationEngine engine = CreateEngine();
        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.False(analytics.HasWaitingData);
        Assert.False(analytics.HasArrivalGapData);
        Assert.False(analytics.HasTurnaroundData);
        Assert.Empty(analytics.WaitingSeries);
        Assert.Empty(analytics.ArrivalSeries);
        Assert.Empty(analytics.TurnaroundSeries);
        Assert.NotEmpty(analytics.WaitingEmptyMessage);
        Assert.NotEmpty(analytics.ArrivalEmptyMessage);
        Assert.NotEmpty(analytics.TurnaroundEmptyMessage);
    }

    [Fact]
    public void PriorityReference_UsesBarChartsAndExactMeanReferenceLines()
    {
        ISimulationEngine engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Priority preemption reference");
        setup.LoadExampleCommand.Execute(null);
        engine.Initialize(setup.BuildConfiguration());
        _ = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.True(analytics.HasWaitingData);
        Assert.True(analytics.HasArrivalGapData);
        Assert.True(analytics.HasTurnaroundData);

        var waitingBars = Assert.IsType<ColumnSeries<CustomerMetricPoint>>(Assert.Single(analytics.WaitingSeries));
        CustomerMetricPoint[] waitingPoints = waitingBars.Values!.ToArray();
        Assert.Equal([7d, 3d, 0d, 1d], waitingPoints.Select(p => p.Value!.Value));
        Assert.Equal(2.75, Assert.Single(analytics.WaitingSections).Yi!.Value, 6);

        var turnaroundBars = Assert.IsType<ColumnSeries<CustomerMetricPoint>>(Assert.Single(analytics.TurnaroundSeries));
        CustomerMetricPoint[] turnaroundPoints = turnaroundBars.Values!.ToArray();
        Assert.Equal([15d, 7d, 2d, 2d], turnaroundPoints.Select(p => p.Value!.Value));
        Assert.Equal(6.5, Assert.Single(analytics.TurnaroundSections).Yi!.Value, 6);

        var arrivalScatter = Assert.IsType<ScatterSeries<ArrivalMetricPoint>>(Assert.Single(analytics.ArrivalSeries));
        ArrivalMetricPoint[] arrivalPoints = arrivalScatter.Values!.ToArray();
        Assert.Equal([2d, 1d, 1d], arrivalPoints.Select(p => p.InterarrivalTime!.Value));
        Assert.Equal(4d / 3d, Assert.Single(analytics.ArrivalSections).Yi!.Value, 6);
    }

    [Fact]
    public void TwoServerReference_PreservesSimultaneousZeroArrivalGapAndZeroWaits()
    {
        ISimulationEngine engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Two-server parallel example");
        setup.LoadExampleCommand.Execute(null);
        engine.Initialize(setup.BuildConfiguration());
        _ = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        var waitingBars = Assert.IsType<ColumnSeries<CustomerMetricPoint>>(Assert.Single(analytics.WaitingSeries));
        Assert.Equal([0d, 0d, 2d, 0d], waitingBars.Values!.Select(p => p.Value!.Value));
        Assert.Equal(0.5, Assert.Single(analytics.WaitingSections).Yi!.Value, 6);

        var turnaroundBars = Assert.IsType<ColumnSeries<CustomerMetricPoint>>(Assert.Single(analytics.TurnaroundSeries));
        Assert.Equal([4d, 3d, 4d, 1d], turnaroundBars.Values!.Select(p => p.Value!.Value));
        Assert.Equal(3.0, Assert.Single(analytics.TurnaroundSections).Yi!.Value, 6);

        var arrivalScatter = Assert.IsType<ScatterSeries<ArrivalMetricPoint>>(Assert.Single(analytics.ArrivalSeries));
        ArrivalMetricPoint[] gaps = arrivalScatter.Values!.ToArray();
        Assert.Equal([0d, 1d, 4d], gaps.Select(p => p.InterarrivalTime!.Value));
        Assert.Equal([0d, 1d, 5d], gaps.Select(p => p.ArrivalTime));
    }

    [Fact]
    public void DefaultStochasticMM1_SwitchesToScatterOverThresholdAndExcludesUnfinishedCustomers()
    {
        ISimulationEngine engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        SimulationConfiguration config = setup.BuildConfiguration();
        engine.Initialize(config);
        SimulationStatistics stats = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.Equal(74, stats.TotalArrivals);
        Assert.Equal(72, stats.CompletedCustomers);
        Assert.True(stats.CompletedCustomers > AnalyticsViewModel.AdaptiveBarChartCustomerThreshold);

        var waitingScatter = Assert.IsType<ScatterSeries<CustomerMetricPoint>>(Assert.Single(analytics.WaitingSeries));
        Assert.Equal(72, waitingScatter.Values!.Count());
        Assert.Equal(stats.AverageWaitingTime, Assert.Single(analytics.WaitingSections).Yi!.Value, 8);

        var turnaroundScatter = Assert.IsType<ScatterSeries<CustomerMetricPoint>>(Assert.Single(analytics.TurnaroundSeries));
        Assert.Equal(72, turnaroundScatter.Values!.Count());
        Assert.Equal(stats.AverageTurnaroundTime, Assert.Single(analytics.TurnaroundSections).Yi!.Value, 8);

        var arrivalScatter = Assert.IsType<ScatterSeries<ArrivalMetricPoint>>(Assert.Single(analytics.ArrivalSeries));
        Assert.Equal(73, arrivalScatter.Values!.Count());
        Assert.Equal(stats.AverageInterarrivalTime, Assert.Single(analytics.ArrivalSections).Yi!.Value, 8);
    }

    [Fact]
    public void UnfinishedCustomersAtHorizon_ExcludesIncompleteFromWaitingAndTurnaroundCharts()
    {
        ISimulationEngine engine = CreateEngine();
        var config = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.FirstComeFirstServed,
            MaxSimulationTime = 5.0,
            ManualCustomers = new ManualCustomerDataset(
            [
                new ManualCustomerRecord(1, 0.0, 10.0),
                new ManualCustomerRecord(2, 2.0, 4.0)
            ])
        };

        engine.Initialize(config);
        SimulationStatistics stats = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.Equal(2, stats.TotalArrivals);
        Assert.Equal(0, stats.CompletedCustomers);
        Assert.False(analytics.HasWaitingData);
        Assert.False(analytics.HasTurnaroundData);
        Assert.True(analytics.HasArrivalGapData);
        Assert.Contains("unfinished", analytics.WaitingEmptyMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unfinished", analytics.TurnaroundEmptyMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static AnalyticsViewModel CreateAnalytics(ISimulationEngine engine) =>
        new(engine, new SimulationVisualizationDataService(), new QueueingAnalysisService());

    private static ISimulationEngine CreateEngine() => new DiscreteEventSimulationEngine(
        new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
}
