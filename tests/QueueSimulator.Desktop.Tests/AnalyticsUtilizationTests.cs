using LiveChartsCore.SkiaSharpView;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Desktop.Tests;

public sealed class AnalyticsUtilizationTests
{
    [Fact]
    public void PriorityReferenceAnalyticsSeriesUsesActualPerServerUtilization()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Priority preemption reference");
        setup.LoadExampleCommand.Execute(null);
        engine.Initialize(setup.BuildConfiguration());
        SimulationStatistics statistics = engine.RunToCompletion();

        var analytics = CreateAnalytics(engine);
        double[] series = Assert.IsType<ColumnSeries<double>>(Assert.Single(analytics.UtilizationSeries)).Values!.ToArray();

        Assert.Equal(15, statistics.TotalSimulationTime, 10);
        Assert.Equal(1, statistics.ServerUtilizations[1], 10);
        Assert.Equal(statistics.ServerResults[0].Utilization, statistics.ServerUtilizations[1], 10);
        Assert.Equal(1, statistics.OverallCapacityUtilization, 10);
        Assert.Equal([1d], series);
    }

    [Fact]
    public void TwoServerReferenceAnalyticsSeriesUsesEachServerUtilization()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, example => example.Name == "Two-server parallel example");
        setup.LoadExampleCommand.Execute(null);
        engine.Initialize(setup.BuildConfiguration());
        SimulationStatistics statistics = engine.RunToCompletion();

        var analytics = CreateAnalytics(engine);
        double[] series = Assert.IsType<ColumnSeries<double>>(Assert.Single(analytics.UtilizationSeries)).Values!.ToArray();

        Assert.Equal(6, statistics.TotalSimulationTime, 10);
        Assert.Equal([5d / 6, 5d / 6], statistics.ServerUtilizations.OrderBy(pair => pair.Key).Select(pair => pair.Value));
        Assert.Equal([5d / 6, 5d / 6], series);
        Assert.Equal(5d / 6, statistics.OverallCapacityUtilization, 10);
    }

    [Fact]
    public void DefaultStochasticSetupHasRequestedMmcTheoryValues()
    {
        var engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        SimulationConfiguration config = setup.BuildConfiguration();
        QueueingAnalysisResult theory = new QueueingAnalysisService().Analyze(config);

        Assert.Equal(QueueingModelType.MM1, config.ModelType);
        Assert.Equal(SchedulingDiscipline.FirstComeFirstServed, config.Discipline);
        Assert.Equal(1, config.ServerCount);
        Assert.Equal(42, config.RandomSeed);
        Assert.Equal(1000, config.MaxSimulationTime);
        Assert.Equal(.1, theory.ArrivalRate.Value!.Value, 10);
        Assert.Equal(.125, theory.ServiceRatePerServer.Value!.Value, 10);
        Assert.Equal(.8, theory.TrafficIntensity.Value!.Value, 10);
        Assert.Equal(.2, theory.ProbabilitySystemEmpty.Value!.Value, 10);
        Assert.Equal(3.2, theory.MeanQueueLength.Value!.Value, 10);
        Assert.Equal(4, theory.MeanNumberInSystem.Value!.Value, 10);
        Assert.Equal(32, theory.MeanWaitingTime.Value!.Value, 10);
        Assert.Equal(40, theory.MeanTurnaroundTime.Value!.Value, 10);
    }

    private static AnalyticsViewModel CreateAnalytics(ISimulationEngine engine) =>
        new(engine, new SimulationVisualizationDataService(), new QueueingAnalysisService());

    private static ISimulationEngine CreateEngine() => new DiscreteEventSimulationEngine(
        new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
}
