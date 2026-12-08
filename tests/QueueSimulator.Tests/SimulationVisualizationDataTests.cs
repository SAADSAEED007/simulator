using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.DependencyInjection;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Tests;

public sealed class SimulationVisualizationDataTests
{
    private static readonly ManualCustomerRecord[] PriorityReference =
    [
        new(1, 0, 8, 3), new(2, 2, 4, 2), new(3, 3, 2, 1), new(4, 4, 1, 1)
    ];

    [Fact]
    public void PriorityReferenceProducesExpectedGanttCustomerQueueAndClassChartData()
    {
        (DiscreteEventSimulationEngine engine, SimulationStatistics stats) = Run(PriorityReference,
            SchedulingDiscipline.PreemptivePriority, 1);
        SimulationVisualizationData data = new SimulationVisualizationDataService()
            .Create(stats, engine.Trace, engine.Configuration);

        Assert.Equal(
        [
            (1, 0d, 2d, false, true, false), (2, 2d, 3d, false, true, false),
            (3, 3d, 5d, false, false, false), (4, 5d, 6d, false, false, false),
            (2, 6d, 9d, false, false, false), (1, 9d, 15d, false, false, false)
        ], data.GanttLanes[0].Intervals
            .Where(interval => !interval.IsIdle)
            .Select(interval => (interval.CustomerId!.Value, interval.StartTime, interval.EndTime,
                interval.WasTruncated, interval.WasPreempted, interval.IsIdle)));
        Assert.Equal(new[] { 7d, 3d, 0d, 1d }, data.WaitingTime.Select(point => point.Value!.Value));
        Assert.Equal(new[] { 15d, 7d, 2d, 2d }, data.TurnaroundTime.Select(point => point.Value!.Value));
        Assert.Equal(
        [
            (0d, 2d, 0), (2d, 3d, 1), (3d, 4d, 2), (4d, 5d, 3),
            (5d, 6d, 2), (6d, 9d, 1), (9d, 15d, 0)
        ], data.QueueLength.Select(interval => (interval.StartTime, interval.EndTime, interval.QueueLength)));
        Assert.Equal(11, data.QueueArea, 10);
        Assert.Equal(stats.TimeWeightedAverageQueueLength * stats.TotalSimulationTime, data.QueueArea, 10);
        Assert.True(data.PriorityGraphsApplicable);
        Assert.Equal([(1, 2, .5), (2, 1, 3d), (3, 1, 7d)],
            data.AverageWaitingByPriority.Select(point => (point.Priority, point.CompletedCustomers, point.AverageValue!.Value)));
        Assert.Equal([(1, 2, 2d), (2, 1, 7d), (3, 1, 15d)],
            data.AverageTurnaroundByPriority.Select(point => (point.Priority, point.CompletedCustomers, point.AverageValue!.Value)));
    }

    [Fact]
    public void ArrivalDataPreservesTiesAndDoesNotInventFirstInterarrival()
    {
        (DiscreteEventSimulationEngine engine, SimulationStatistics stats) = Run(
            [new(9, 0, 1), new(4, 0, 1), new(7, 2, 1)], SchedulingDiscipline.FirstComeFirstServed, 1);
        SimulationVisualizationData data = new SimulationVisualizationDataService()
            .Create(stats, engine.Trace, engine.Configuration);

        Assert.Equal([(9, 0d, (double?)null), (4, 0d, 0d), (7, 2d, 2d)],
            data.Arrivals.Select(point => (point.CustomerId, point.ArrivalTime, point.InterarrivalTime)));
        Assert.Equal(new[] { 9, 4, 7 }, data.WaitingTime.Select(point => point.CustomerId));
    }

    [Fact]
    public void MultiserverGanttKeepsParallelLanesAndShowsIdleAndUnusedServers()
    {
        (DiscreteEventSimulationEngine engine, SimulationStatistics stats) = Run(
            [new(1, 1, 2), new(2, 1, 3)], SchedulingDiscipline.FirstComeFirstServed, 3, 7);
        SimulationVisualizationData data = new SimulationVisualizationDataService()
            .Create(stats, engine.Trace, engine.Configuration);

        Assert.Equal(3, data.GanttLanes.Count);
        Assert.Equal([(1, 1d, 3d), (2, 1d, 4d)], data.GanttLanes.Take(2)
            .Select(lane => (lane.ServerId, lane.Intervals.Single(interval => !interval.IsIdle).StartTime,
                lane.Intervals.Single(interval => !interval.IsIdle).EndTime)));
        Assert.All(data.GanttLanes, lane => Assert.Contains(lane.Intervals, interval => interval.IsIdle));
        Assert.Equal([(3, 0d, 7d)], data.GanttLanes[2].Intervals
            .Select(interval => (interval.ServerId, interval.StartTime, interval.EndTime)));
    }

    [Fact]
    public void SimultaneousMultiserverDeparturesRemainParallelAndAreNotDuplicated()
    {
        (DiscreteEventSimulationEngine engine, SimulationStatistics stats) = Run(
            [new(1, 0, 2), new(2, 0, 2)], SchedulingDiscipline.FirstComeFirstServed, 2);
        SimulationVisualizationData data = new SimulationVisualizationDataService()
            .Create(stats, engine.Trace, engine.Configuration);

        Assert.Equal(2, data.GanttLanes.Count);
        Assert.All(data.GanttLanes, lane => Assert.Equal(1,
            lane.Intervals.Count(interval => !interval.IsIdle && interval.StartTime == 0 && interval.EndTime == 2)));
        Assert.Equal(2, engine.Trace.Count(record => record.EventType == SimulationEventType.Departure && record.Timestamp == 2));
        Assert.Equal(0, data.QueueArea, 10);
    }

    [Fact]
    public void TruncatedServiceAndUnfinishedCustomersRemainUnavailableAtHorizon()
    {
        (DiscreteEventSimulationEngine engine, SimulationStatistics stats) = Run(
            [new(1, 0, 8)], SchedulingDiscipline.FirstComeFirstServed, 1, 3);
        SimulationVisualizationData data = new SimulationVisualizationDataService()
            .Create(stats, engine.Trace, engine.Configuration);

        GanttIntervalData service = Assert.Single(data.GanttLanes[0].Intervals, interval => !interval.IsIdle);
        Assert.Equal((0d, 3d, true), (service.StartTime, service.EndTime, service.WasTruncated));
        Assert.Null(Assert.Single(data.WaitingTime).Value);
        Assert.Null(Assert.Single(data.TurnaroundTime).Value);
        Assert.DoesNotContain(data.QueueLength, interval => interval.Duration <= 0);
    }

    [Fact]
    public void EmptySnapshotAndResetClearEveryChartDataset()
    {
        var engine = CreateEngine();
        engine.Initialize(Configuration([new(1, 0, 1)], SchedulingDiscipline.FirstComeFirstServed, 2, 4));
        SimulationStatistics populated = engine.RunToCompletion();
        SimulationVisualizationDataService service = new();
        SimulationVisualizationData beforeReset = service.Create(populated, engine.Trace, engine.Configuration);
        Assert.NotEmpty(beforeReset.WaitingTime);

        engine.Initialize(Configuration([new(2, 0, 1)], SchedulingDiscipline.FirstComeFirstServed, 1, 5));
        SimulationVisualizationData reset = service.Create(engine.GetSnapshot(), engine.Trace, engine.Configuration);
        Assert.Empty(reset.WaitingTime);
        Assert.Empty(reset.Arrivals);
        Assert.Empty(reset.TurnaroundTime);
        Assert.Empty(reset.QueueLength);
        Assert.Empty(reset.GanttLanes[0].Intervals);

        SimulationStatistics nextRun = engine.RunToCompletion();
        SimulationVisualizationData next = service.Create(nextRun, engine.Trace, engine.Configuration);
        Assert.Equal(new[] { 2 }, next.WaitingTime.Select(point => point.CustomerId));
        Assert.Single(beforeReset.WaitingTime);
    }

    [Fact]
    public void OrdinaryFcfsMarksPriorityChartsNotApplicableAndEmptyPriorityAveragesUnavailable()
    {
        (DiscreteEventSimulationEngine engine, SimulationStatistics stats) = Run(
            [new(1, 0, 5, 0), new(2, 1, 1, 0)], SchedulingDiscipline.FirstComeFirstServed, 1, 2);
        SimulationVisualizationData data = new SimulationVisualizationDataService()
            .Create(stats, engine.Trace, engine.Configuration);

        Assert.False(data.PriorityGraphsApplicable);
        Assert.All(data.AverageWaitingByPriority, point => Assert.Null(point.AverageValue));
    }

    private static (DiscreteEventSimulationEngine Engine, SimulationStatistics Statistics) Run(
        IReadOnlyList<ManualCustomerRecord> customers,
        SchedulingDiscipline discipline,
        int servers,
        double? horizon = null)
    {
        DiscreteEventSimulationEngine engine = CreateEngine();
        engine.Initialize(Configuration(customers, discipline, servers, horizon));
        return (engine, engine.RunToCompletion());
    }

    private static SimulationConfiguration Configuration(
        IReadOnlyList<ManualCustomerRecord> customers,
        SchedulingDiscipline discipline,
        int servers,
        double? horizon = null) => new()
    {
        ModelType = servers == 1 ? QueueingModelType.MM1 : QueueingModelType.MMC,
        ServerCount = servers,
        Discipline = discipline,
        ManualCustomers = new ManualCustomerDataset(customers),
        MaxSimulationTime = horizon,
        MaxCustomers = null
    };

    private static DiscreteEventSimulationEngine CreateEngine()
    {
        return new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
    }
}
