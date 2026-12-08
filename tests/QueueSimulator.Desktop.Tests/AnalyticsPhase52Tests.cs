using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Desktop.Tests;

public sealed class AnalyticsPhase52Tests
{
    [Fact]
    public void EmptyState_HidesUtilizationAndQueueCharts()
    {
        ISimulationEngine engine = CreateEngine();
        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.False(analytics.HasUtilizationData);
        Assert.False(analytics.HasQueueLengthData);
        Assert.Empty(analytics.UtilizationSeries);
        Assert.Empty(analytics.QueueSeries);
        Assert.NotEmpty(analytics.UtilizationEmptyMessage);
        Assert.NotEmpty(analytics.QueueEmptyMessage);
    }

    [Fact]
    public void UtilizationChart_FormatsPercentAxisAndDataLabelsWhilePreservingFractionValues()
    {
        ISimulationEngine engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedExample = Assert.Single(setup.ManualExamples, e => e.Name == "Two-server parallel example");
        setup.LoadExampleCommand.Execute(null);
        engine.Initialize(setup.BuildConfiguration());
        _ = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.True(analytics.HasUtilizationData);
        var series = Assert.IsType<ColumnSeries<double>>(Assert.Single(analytics.UtilizationSeries));
        Assert.Equal([5d / 6d, 5d / 6d], series.Values!.ToArray());
        Assert.NotNull(series.DataLabelsPaint);
        Assert.Equal("0%", analytics.YAxes[0].Labeler!(0.0));
        Assert.Equal("100%", analytics.YAxes[0].Labeler!(1.0));
        Assert.Equal(string.Empty, analytics.YAxes[0].Labeler!(1.1));
        Assert.Equal(-0.5, analytics.XAxes[0].MinLimit);
        Assert.Equal(1.5, analytics.XAxes[0].MaxLimit);
    }

    [Fact]
    public void WaitingAndArrivalScatter_ResetHorizontalRangeAndPadZeroBaseline()
    {
        ISimulationEngine engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        engine.Initialize(setup.BuildConfiguration());
        _ = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.Equal(0.5, analytics.WaitingXAxes[0].MinLimit);
        Assert.Equal(72.5, analytics.WaitingXAxes[0].MaxLimit);
        Assert.True(analytics.WaitingYAxes[0].MinLimit < 0);
        Assert.Equal(string.Empty, analytics.WaitingYAxes[0].Labeler!(-1));

        Assert.True(analytics.ArrivalXAxes[0].MinLimit < 0);
        Assert.True(analytics.ArrivalXAxes[0].MaxLimit > 990);
        Assert.True(analytics.ArrivalYAxes[0].MinLimit < 0);
    }

    [Fact]
    public void QueueLengthChart_UsesStepLineWithMeanReferenceLineAndCustomerAxis()
    {
        ISimulationEngine engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        engine.Initialize(setup.BuildConfiguration());
        SimulationStatistics stats = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.True(analytics.HasQueueLengthData);
        var stepSeries = Assert.IsType<StepLineSeries<LiveChartsCore.Defaults.ObservablePoint>>(Assert.Single(analytics.QueueSeries));
        Assert.Equal(0, stepSeries.GeometrySize);
        var fill = Assert.IsType<SolidColorPaint>(stepSeries.Fill);
        Assert.Equal((byte)36, fill.Color.Alpha);

        Assert.Contains("customers", analytics.QueueYAxes[0].Name, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Minutes", analytics.QueueYAxes[0].Name, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0d, analytics.QueueXAxes[0].MinLimit);
        Assert.Equal(stats.TotalSimulationTime, analytics.QueueXAxes[0].MaxLimit);
        Assert.Equal(stats.TimeWeightedAverageQueueLength, Assert.Single(analytics.QueueSections).Yi!.Value, 8);
    }

    [Fact]
    public void PriorityMetrics_ExcludesIncompleteClassesAndBuildsConsistentLegend()
    {
        ISimulationEngine engine = CreateEngine();
        var config = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            MaxSimulationTime = 10.0,
            ManualCustomers = new ManualCustomerDataset(
            [
                new ManualCustomerRecord(1, 0.0, 8.0, Priority: 3),
                new ManualCustomerRecord(2, 2.0, 4.0, Priority: 2),
                new ManualCustomerRecord(3, 3.0, 2.0, Priority: 1),
                new ManualCustomerRecord(4, 5.0, 1.0, Priority: 2)
            ])
        };

        engine.Initialize(config);
        _ = engine.RunToCompletion();
        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.True(analytics.PriorityGraphsApplicable);
        Assert.True(analytics.HasPriorityChartData);
        // Priority 3 (C1) is unfinished at t=10, so only P1 and P2 are plotted
        Assert.Equal(2, analytics.PriorityLegendChips.Count);
        Assert.StartsWith("P1", analytics.PriorityLegendChips[0].Label);
        Assert.StartsWith("P2", analytics.PriorityLegendChips[1].Label);
        Assert.NotEqual(analytics.PriorityLegendChips[0].ColorHex, analytics.PriorityLegendChips[1].ColorHex);
        Assert.Contains("Priority 3: unavailable", analytics.PriorityDescription);
    }

    [Fact]
    public void TheoryComparison_FormatsReadableNamesPercentagesAndPercentagePoints()
    {
        ISimulationEngine engine = CreateEngine();
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        setup.SelectedModelType = QueueingModelType.MG1;
        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;
        setup.ServiceDistributionEditor.DistributionType = DistributionType.Uniform;
        setup.ServiceDistributionEditor.Minimum = 2;
        setup.ServiceDistributionEditor.Maximum = 12;
        engine.Initialize(setup.BuildConfiguration());
        _ = engine.RunToCompletion();

        AnalyticsViewModel analytics = CreateAnalytics(engine);

        Assert.Contains("M/G/1", analytics.AnalysisSummary);
        Assert.Contains("Preemptive-Resume Priority", analytics.AnalysisSummary);
        Assert.DoesNotContain("MG1", analytics.AnalysisSummary);
        Assert.DoesNotContain("PreemptivePriority", analytics.AnalysisSummary);

        TheoryComparisonRow waitRow = Assert.Single(analytics.TheoryRows, r => r.MetricName == "Mean total waiting time");
        Assert.Equal("—", waitRow.ReferenceValue);
        Assert.Equal("Unavailable", waitRow.Classification);
        Assert.Equal("—", waitRow.SignedDifference);
        Assert.Equal("—", waitRow.AbsoluteDifference);
        Assert.Equal("—", waitRow.PercentageError);

        TheoryComparisonRow utilRow = Assert.Single(analytics.TheoryRows, r => r.MetricName == "Overall capacity utilization");
        Assert.EndsWith("%", utilRow.SimulatedValue);
        Assert.EndsWith("%", utilRow.ReferenceValue);
        Assert.EndsWith(" pp", utilRow.SignedDifference);
        Assert.EndsWith(" pp", utilRow.AbsoluteDifference);
        Assert.EndsWith("%", utilRow.PercentageError);
    }

    private static AnalyticsViewModel CreateAnalytics(ISimulationEngine engine) =>
        new(engine, new SimulationVisualizationDataService(), new QueueingAnalysisService());

    private static ISimulationEngine CreateEngine() => new DiscreteEventSimulationEngine(
        new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
}

