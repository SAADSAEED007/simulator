using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class DeterministicEngineScenariosTests
{
    [Fact]
    public void ScenarioA_SingleServerFcfs_MatchesHandCalculation()
    {
        SimulationStatistics stats = Run(
            arrivals: [2, 1],
            services: [4, 3, 2],
            maxCustomers: 3);

        Assert.Equal(3, stats.TotalArrivals);
        Assert.Equal(3, stats.CompletedCustomers);
        Assert.Equal(9, stats.TotalSimulationTime, 6);
        Assert.Equal(2, stats.AverageWaitingTime, 6);
        Assert.Equal(5, stats.AverageTurnaroundTime, 6);
        Assert.Equal(2, stats.AverageResponseTime, 6);
        Assert.Equal(6.0 / 9.0, stats.TimeWeightedAverageQueueLength, 6);
        Assert.Equal(15.0 / 9.0, stats.TimeWeightedAverageNumberInSystem, 6);
        Assert.Equal(2.0 / 3.0, stats.ProbabilityAnArrivalWaited, 6);
        Assert.Equal(9, stats.ServerUtilizations[1] * stats.TotalSimulationTime, 6);
        Assert.Equal(9, stats.ObservedBusyTime, 6);
        Assert.Equal(0, stats.ObservedIdleTime, 6);
        Assert.Equal([(0.0, 4.0), (4.0, 7.0), (7.0, 9.0)],
            stats.GanttSegments.Select(s => (s.StartTime, s.EndTime)));
    }

    [Fact]
    public void ScenarioB_DeparturePrecedesEqualTimeArrival()
    {
        SimulationStatistics stats = Run(
            arrivals: [3],
            services: [3, 2],
            maxCustomers: 2);

        Assert.Equal(5, stats.TotalSimulationTime, 6);
        Assert.Equal(2, stats.CompletedCustomers);
        Assert.Equal(0, stats.AverageWaitingTime, 6);

        SimulationTraceRecord[] atThree = EngineTrace([3], [3, 2], maxCustomers: 2)
            .Where(t => t.Timestamp == 3)
            .ToArray();
        Assert.Equal([SimulationEventType.Departure, SimulationEventType.Arrival],
            atThree.Select(t => t.EventType));
    }

    [Fact]
    public void ScenarioC_HorizonTruncatesActiveServiceWithoutCompletingIt()
    {
        DiscreteEventSimulationEngine engine = Create([2, 1, 2], [4, 3, 2], maxTime: 5);
        SimulationStatistics stats = engine.RunToCompletion();

        Assert.Equal(3, stats.TotalArrivals);
        Assert.Equal(1, stats.CompletedCustomers);
        Assert.Equal(5, stats.TotalSimulationTime, 6);
        Assert.Equal(5, stats.ServerUtilizations[1] * 5, 6);
        Assert.Equal(0.8, stats.TimeWeightedAverageQueueLength, 6);
        Assert.Equal(2, stats.GanttSegments.Count);
        Assert.True(stats.GanttSegments.Single(s => s.CustomerId == 2).WasTruncated);
        Assert.Equal(5, stats.GanttSegments.Sum(s => s.Duration), 6);
        Assert.Equal(SimulationTerminationReason.MaximumSimulationTimeReached, engine.TerminationReason);
    }

    [Fact]
    public void ScenarioD_DepartureAtHorizonRunsBeforeEndAndArrivalIsNotAdmitted()
    {
        DiscreteEventSimulationEngine engine = Create([2, 3], [5, 3], maxTime: 5);
        SimulationStatistics stats = engine.RunToCompletion();

        Assert.Equal(2, stats.TotalArrivals);
        Assert.Equal(1, stats.CompletedCustomers);
        Assert.Equal(5, stats.TotalSimulationTime, 6);
        Assert.Contains(stats.GanttSegments, s => s.CustomerId == 1 && !s.WasTruncated);
        Assert.Contains(engine.Trace, t => t.Timestamp == 5 && t.EventType == SimulationEventType.Departure);
        Assert.DoesNotContain(engine.Trace, t => t.EventType == SimulationEventType.Arrival && t.Timestamp == 5);
    }

    [Fact]
    public void ScenarioE_PreemptiveResumeRemovesObsoleteDeparture()
    {
        DiscreteEventSimulationEngine engine = Create(
            [2], [6, 2], maxCustomers: 2, discipline: SchedulingDiscipline.PreemptivePriority, seed: 5);
        SimulationStatistics stats = engine.RunToCompletion();

        Assert.Equal(2, stats.CompletedCustomers);
        Assert.Equal(8, stats.TotalSimulationTime, 6);
        Assert.Equal(1, stats.PreemptionCount);
        Assert.Equal(2, stats.GanttSegments.Count(s => s.CustomerId == 1));
        Assert.Equal(1, stats.GanttSegments.Count(s => s.CustomerId == 2));
        Assert.Equal(6, stats.GanttSegments.Where(s => s.CustomerId == 1).Sum(s => s.Duration), 6);
        Assert.Equal(2, stats.GanttSegments.Where(s => s.CustomerId == 2).Sum(s => s.Duration), 6);
    }

    [Fact]
    public void ReinitializingTheSameEngineResetsTraceAndResults()
    {
        DiscreteEventSimulationEngine engine = Create([2], [2], maxCustomers: 1);
        SimulationStatistics first = engine.RunToCompletion();
        int firstTraceCount = engine.Trace.Count;

        engine.Initialize(new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            MaxCustomers = 1,
            MaxSimulationTime = null,
            ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 },
            ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 }
        });
        SimulationStatistics second = engine.RunToCompletion();

        Assert.Equal(first.TotalSimulationTime, second.TotalSimulationTime, 6);
        Assert.Equal(first.CompletedCustomers, second.CompletedCustomers);
        Assert.Equal(firstTraceCount, engine.Trace.Count);
    }

    [Fact]
    public void ManualDatasetRunsInOriginalOrderWithoutStochasticArrivalGeneration()
    {
        var engine = new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ManualCustomers = new ManualCustomerDataset(
            [new ManualCustomerRecord(10, 0, 2), new ManualCustomerRecord(20, 0, 1)]),
            MaxSimulationTime = null,
            MaxCustomers = null,
            ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 },
            ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 }
        });

        SimulationStatistics stats = engine.RunToCompletion();

        Assert.Equal(2, stats.TotalArrivals);
        Assert.Equal(2, stats.CompletedCustomers);
        Assert.Equal([10, 20], stats.GanttSegments.Select(s => s.CustomerId));
    }

    [Fact]
    public void ScenarioB_IdleIntervalsAndSimultaneousArrivalsMatchIndependentFcfsOracle()
    {
        SimulationStatistics stats = RunManual(
        [
            new ManualCustomerRecord(1, 0, 2),
            new ManualCustomerRecord(2, 1, 3),
            new ManualCustomerRecord(3, 1, 1),
            new ManualCustomerRecord(4, 6, 1),
            new ManualCustomerRecord(5, 10, 2)
        ]);

        AssertOracle(stats, [
            new ExpectedCustomer(1, 0, 0, 2),
            new ExpectedCustomer(2, 1, 2, 5),
            new ExpectedCustomer(3, 1, 5, 6),
            new ExpectedCustomer(4, 6, 6, 7),
            new ExpectedCustomer(5, 10, 10, 12)
        ]);
        Assert.Equal(12, stats.TotalSimulationTime, 6);
        Assert.Equal(9, stats.ObservedBusyTime, 6);
        Assert.Equal(3, stats.ObservedIdleTime, 6);
        Assert.Equal(5.0 / 12.0, stats.TimeWeightedAverageQueueLength, 6);
        Assert.Equal(14.0 / 12.0, stats.TimeWeightedAverageNumberInSystem, 6);
        Assert.Equal(2.0 / 5.0, stats.ProbabilityAnArrivalWaited, 6);
    }

    [Fact]
    public void ScenarioC_CompletelyIdleBeforeFirstArrivalIsHandled()
    {
        SimulationStatistics stats = RunManual(
        [new ManualCustomerRecord(1, 5, 2), new ManualCustomerRecord(2, 10, 1)]);

        Assert.Equal(11, stats.TotalSimulationTime, 6);
        Assert.Equal(3, stats.ObservedBusyTime, 6);
        Assert.Equal(8, stats.ObservedIdleTime, 6);
        Assert.Equal(0, stats.TimeWeightedAverageQueueLength, 6);
        Assert.Equal(0, stats.AverageResponseTime, 6);
    }

    [Fact]
    public void ScenarioD_OverloadedFiniteDemonstrationRemainsValid()
    {
        SimulationStatistics stats = RunManual(Enumerable.Range(0, 5)
            .Select(i => new ManualCustomerRecord(i + 1, i, 2)));

        Assert.Equal(2, stats.AverageWaitingTime, 6);
        Assert.Equal(4, stats.AverageTurnaroundTime, 6);
        Assert.Equal(10, stats.TotalSimulationTime, 6);
        Assert.Equal(2, stats.AverageRequiredServiceDuration, 6);
    }

    private static SimulationStatistics RunManual(IEnumerable<ManualCustomerRecord> customers)
    {
        var engine = new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ManualCustomers = new ManualCustomerDataset(customers),
            MaxSimulationTime = null,
            MaxCustomers = null,
            ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 },
            ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 }
        });
        return engine.RunToCompletion();
    }

    private static void AssertOracle(SimulationStatistics stats, IReadOnlyList<ExpectedCustomer> expected)
    {
        CustomerResult[] actual = stats.CustomerResults.OrderBy(c => c.Id).ToArray();
        Assert.Equal(expected.Count, actual.Length);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Id, actual[i].Id);
            Assert.Equal(expected[i].Arrival, actual[i].ArrivalTime, 6);
            Assert.Equal(expected[i].Start, actual[i].FirstServiceStartTime!.Value, 6);
            Assert.Equal(expected[i].Departure, actual[i].DepartureTime!.Value, 6);
            Assert.Equal(expected[i].Start - expected[i].Arrival, actual[i].WaitingTime!.Value, 6);
            Assert.Equal(expected[i].Departure - expected[i].Arrival, actual[i].TurnaroundTime!.Value, 6);
            Assert.Equal(expected[i].Start - expected[i].Arrival, actual[i].ResponseTime!.Value, 6);
        }
    }

    private sealed record ExpectedCustomer(int Id, double Arrival, double Start, double Departure);

    private static SimulationStatistics Run(int[] arrivals, int[] services, int? maxCustomers = null, double? maxTime = null)
        => Create(arrivals, services, maxCustomers, maxTime).RunToCompletion();

    private static IReadOnlyList<SimulationTraceRecord> EngineTrace(int[] arrivals, int[] services, int? maxCustomers = null)
    {
        DiscreteEventSimulationEngine engine = Create(arrivals, services, maxCustomers);
        engine.RunToCompletion();
        return engine.Trace;
    }

    private static DiscreteEventSimulationEngine Create(
        int[] arrivals,
        int[] services,
        int? maxCustomers = null,
        double? maxTime = null,
        SchedulingDiscipline discipline = SchedulingDiscipline.FirstComeFirstServed,
        int seed = 42)
    {
        var engine = new DiscreteEventSimulationEngine(
            new SimulationClock(),
            new FutureEventList(),
            new CustomerQueue(),
            new ServerPool(),
            new StatisticsCollector(),
            new SequenceSampler(arrivals),
            new SequenceSampler(services));

        engine.Initialize(new SimulationConfiguration
        {
            ModelType = discipline == SchedulingDiscipline.PreemptivePriority ? QueueingModelType.MM1 : QueueingModelType.GG1,
            Discipline = discipline,
            RandomSeed = seed,
            MaxCustomers = maxCustomers,
            MaxSimulationTime = maxTime,
            ArrivalDistribution = discipline == SchedulingDiscipline.PreemptivePriority
                ? new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1 }
                : new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 },
            ServiceDistribution = discipline == SchedulingDiscipline.PreemptivePriority
                ? new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1 }
                : new DistributionConfiguration { DistributionType = DistributionType.Deterministic, Mean = 1 }
        });
        return engine;
    }

    private sealed class SequenceSampler(int[] values) : IDistributionSampler
    {
        private int _index;

        public DistributionType DistributionType => DistributionType.Deterministic;

        public DistributionMoments Moments => new(values.Length > 0 ? values.Average() : 1, 0);

        public double Sample(IRandomSource randomSource)
        {
            return values[_index++ % values.Length];
        }
    }
}
