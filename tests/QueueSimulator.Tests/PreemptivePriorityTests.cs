using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Events;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class PreemptivePriorityTests
{
    private static readonly ManualCustomerRecord[] ReferenceCustomers =
    [
        new(1, 0, 8, 3),
        new(2, 2, 4, 2),
        new(3, 3, 2, 1),
        new(4, 4, 1, 1)
    ];

    [Fact]
    public void MandatoryReferenceCase_MatchesHandCalculatedCustomersSegmentsAndPriorityStatistics()
    {
        SimulationStatistics stats = RunManual(ReferenceCustomers);

        Assert.Equal(15, stats.TotalSimulationTime, 10);
        Assert.Equal(15, stats.ObservedBusyTime, 10);
        Assert.Equal(11, stats.TimeWeightedAverageQueueLength * stats.TotalSimulationTime, 10);
        Assert.Equal(26, stats.TimeWeightedAverageNumberInSystem * stats.TotalSimulationTime, 10);
        Assert.Equal(1, stats.OverallCapacityUtilization, 10);
        Assert.Equal(.25, stats.ProbabilityAnArrivalWaited, 10);
        Assert.Equal(.75, stats.ProbabilityCustomerExperiencedAnyWaiting, 10);
        Assert.Equal(2.75, stats.AverageWaitingTime, 10);
        Assert.Equal(6.5, stats.AverageTurnaroundTime, 10);
        Assert.Equal(.25, stats.AverageResponseTime, 10);

        CustomerResult[] customers = stats.CustomerResults.OrderBy(c => c.Id).ToArray();
        Assert.Equal([15d, 9d, 5d, 6d], customers.Select(c => c.DepartureTime!.Value));
        Assert.Equal([7d, 3d, 0d, 1d], customers.Select(c => c.WaitingTime!.Value));
        Assert.Equal([15d, 7d, 2d, 2d], customers.Select(c => c.TurnaroundTime!.Value));
        Assert.Equal([0d, 0d, 0d, 1d], customers.Select(c => c.ResponseTime!.Value));
        Assert.Equal([1, 1, 0, 0], customers.Select(c => c.PreemptionCount));
        Assert.All(customers, c => Assert.Equal(0, c.RemainingServiceTime, 10));

        GanttSegment[] gantt = stats.GanttSegments.OrderBy(g => g.StartTime).ToArray();
        Assert.Equal(
        [
            (1, 0d, 2d, true, false),
            (2, 2d, 3d, true, false),
            (3, 3d, 5d, false, false),
            (4, 5d, 6d, false, false),
            (2, 6d, 9d, false, false),
            (1, 9d, 15d, false, false)
        ], gantt.Select(g => (g.CustomerId, g.StartTime, g.EndTime, g.WasPreempted, g.WasTruncated)));
        Assert.Equal(15, gantt.Sum(g => g.Duration), 10);
        AssertConservation(stats);

        AssertPriority(stats, 1, 2, 2, 0, .5, .5, 2, 0);
        AssertPriority(stats, 2, 1, 1, 0, 3, 0, 7, 1);
        AssertPriority(stats, 3, 1, 1, 0, 7, 0, 15, 1);
        Assert.Equal(new double?[] { 1.5, 4, 8 }, stats.PriorityStatistics.OrderBy(p => p.Priority)
            .Select(p => p.AverageRequiredServiceDuration));
    }

    [Fact]
    public void PriorityServiceRequirementIncludesUnfinishedAndInterruptedCustomersExactlyOnce()
    {
        SimulationStatistics stats = RunManual([new(1, 0, 10, 3), new(2, 2, 2, 1)], horizon: 4);
        PriorityStatistics unfinished = Assert.Single(stats.PriorityStatistics, item => item.Priority == 3);
        PriorityStatistics completed = Assert.Single(stats.PriorityStatistics, item => item.Priority == 1);

        Assert.Equal(1, unfinished.UnfinishedCustomers);
        Assert.Null(unfinished.AverageWaitingTime);
        Assert.Equal(10, unfinished.AverageRequiredServiceDuration);
        Assert.Equal(2, completed.AverageRequiredServiceDuration);
        Assert.Equal(1, stats.CustomerResults.Single(customer => customer.Id == 1).PreemptionCount);
    }

    [Fact]
    public void ConfiguredPriorityClassWithoutArrivalsHasUnavailableMeans()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            PriorityProbabilities = new Dictionary<int, double> { [1] = 1, [2] = 0 },
            FirstArrivalAtTimeZero = true,
            MaxCustomers = 1,
            MaxSimulationTime = null,
            ArrivalDistribution = new() { DistributionType = DistributionType.Exponential, Rate = .5 },
            ServiceDistribution = new() { DistributionType = DistributionType.Exponential, Rate = 1 }
        };

        PriorityStatistics emptyClass = Assert.Single(Run(configuration).PriorityStatistics, item => item.Priority == 2);
        Assert.Equal(0, emptyClass.AdmittedCustomers);
        Assert.Null(emptyClass.AverageRequiredServiceDuration);
        Assert.Null(emptyClass.AverageWaitingTime);
    }

    [Fact]
    public void LowerPriorityArrivalDoesNotInterruptHigherPriorityService()
    {
        SimulationStatistics stats = RunManual([new(1, 0, 5, 1), new(2, 2, 1, 3)]);

        Assert.Equal(0, stats.PreemptionCount);
        Assert.Equal([(1, 0d, 5d), (2, 5d, 6d)],
            stats.GanttSegments.Select(g => (g.CustomerId, g.StartTime, g.EndTime)));
        Assert.Equal([0, 0], stats.CustomerResults.OrderBy(c => c.Id).Select(c => c.PreemptionCount));
    }

    [Fact]
    public void EqualPriorityCustomersRemainFifoAndDoNotPreempt()
    {
        SimulationStatistics stats = RunManual([new(1, 0, 3, 2), new(2, 1, 1, 2), new(3, 2, 1, 2)]);

        Assert.Equal(0, stats.PreemptionCount);
        Assert.Equal([(1, 0d, 3d), (2, 3d, 4d), (3, 4d, 5d)],
            stats.GanttSegments.Select(g => (g.CustomerId, g.StartTime, g.EndTime)));
    }

    [Fact]
    public void OneCustomerCanBePreemptedMoreThanOnceAndResumesRemainingWork()
    {
        SimulationStatistics stats = RunManual(
        [new(1, 0, 10, 3), new(2, 1, 1, 2), new(3, 3, 1, 1)]);
        CustomerResult c1 = stats.CustomerResults.Single(c => c.Id == 1);

        Assert.Equal(2, c1.PreemptionCount);
        Assert.Equal(12, c1.DepartureTime!.Value, 10);
        Assert.Equal(10, stats.GanttSegments.Where(g => g.CustomerId == 1).Sum(g => g.Duration), 10);
        Assert.Equal([(0d, 1d), (2d, 3d), (4d, 12d)],
            stats.GanttSegments.Where(g => g.CustomerId == 1).Select(g => (g.StartTime, g.EndTime)));
        AssertConservation(stats);
    }

    [Fact]
    public void InterruptedCustomerKeepsOriginalArrivalOrderWithinEqualPriorityClass()
    {
        SimulationStatistics stats = RunManual(
        [new(1, 0, 20, 4), new(2, 1, 5, 2), new(3, 2, 1, 2), new(4, 3, 1, 1)]);

        GanttSegment resumed = stats.GanttSegments.Single(g => g.CustomerId == 2 && g.StartTime == 4);
        Assert.Equal(7, resumed.EndTime, 10);
        Assert.Equal(7, stats.CustomerResults.Single(c => c.Id == 2).DepartureTime!.Value, 10);
        Assert.Equal(7, stats.CustomerResults.Single(c => c.Id == 3).FirstServiceStartTime!.Value, 10);
    }

    [Fact]
    public void NestedHigherPriorityArrivalsPreemptInPriorityOrder()
    {
        SimulationStatistics stats = RunManual(ReferenceCustomers);

        Assert.Equal(1, stats.CustomerResults.Single(c => c.Id == 1).PreemptionCount);
        Assert.Equal(1, stats.CustomerResults.Single(c => c.Id == 2).PreemptionCount);
        Assert.Equal(0, stats.CustomerResults.Single(c => c.Id == 3).PreemptionCount);
        Assert.Equal([1, 2, 3, 4, 2, 1], stats.GanttSegments.OrderBy(g => g.StartTime).Select(g => g.CustomerId));
    }

    [Fact]
    public void MultiServerPriorityPreemptsLowestPriorityBusyServerAndResumesItsRemainingService()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MGC,
            ServerCount = 2,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            ManualCustomers = new ManualCustomerDataset(
            [new(1, 0, 10, 2), new(2, 0, 8, 3), new(3, 1, 1, 1)]),
            MaxCustomers = null,
            MaxSimulationTime = null
        };
        SimulationStatistics stats = Run(configuration);

        GanttSegment interrupted = Assert.Single(stats.GanttSegments, segment => segment.CustomerId == 2 && segment.WasPreempted);
        Assert.Equal(2, interrupted.ServerId);
        Assert.Equal(0, interrupted.StartTime, 10);
        Assert.Equal(1, interrupted.EndTime, 10);
        Assert.Equal((2, 9d), (stats.CustomerResults.Single(customer => customer.Id == 2).AssignedServerId!.Value,
            stats.CustomerResults.Single(customer => customer.Id == 2).DepartureTime!.Value));
        Assert.Equal(1, stats.CustomerResults.Single(customer => customer.Id == 2).WaitingTime!.Value, 10);
        Assert.Equal(1, stats.PreemptionCount);
        Assert.Equal(1, stats.ServerResults.Single(server => server.ServerId == 1).CompletedCustomers);
        Assert.Equal(2, stats.ServerResults.Single(server => server.ServerId == 2).CompletedCustomers);
        AssertConservation(stats);
    }

    [Fact]
    public void MultiServerPriorityUsesStableServerIdTieBreakWhenVictimPriorityAndStartTimeTie()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MGC,
            ServerCount = 2,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            ManualCustomers = new ManualCustomerDataset(
            [new(1, 0, 10, 3), new(2, 0, 8, 3), new(3, 1, 1, 1)]),
            MaxCustomers = null,
            MaxSimulationTime = null
        };

        SimulationStatistics stats = Run(configuration);
        GanttSegment interrupted = Assert.Single(stats.GanttSegments, segment => segment.WasPreempted);

        Assert.Equal(1, interrupted.ServerId);
        Assert.Equal(1, interrupted.CustomerId);
        Assert.Equal(1, stats.CustomerResults.Single(customer => customer.Id == 1).PreemptionCount);
        Assert.Equal(1, stats.PreemptionCount);
        AssertConservation(stats);
    }

    [Fact]
    public void StochasticMgCWithGeneralServiceAndPriorityRunsReproduciblyAndRecordsPreemptions()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MGC,
            ServerCount = 2,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            RandomSeed = 42,
            FirstArrivalAtTimeZero = true,
            PriorityProbabilities = new Dictionary<int, double> { [1] = .5, [2] = .5 },
            ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = .5 },
            ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Uniform, Minimum = 2, Maximum = 4 },
            MaxCustomers = 100,
            MaxSimulationTime = null
        };

        SimulationStatistics first = Run(configuration);
        SimulationStatistics second = Run(configuration);

        Assert.Equal(100, first.TotalArrivals);
        Assert.Equal(100, first.CompletedCustomers);
        Assert.Equal(2, first.ServerResults.Count);
        Assert.True(first.PreemptionCount > 0);
        Assert.Equal([1, 2], first.PriorityStatistics.Select(item => item.Priority));
        Assert.Equal(first.CustomerResults, second.CustomerResults);
        Assert.Equal(first.GanttSegments, second.GanttSegments);
        Assert.Equal(first.PriorityStatistics, second.PriorityStatistics);
        AssertConservation(first);
    }

    [Fact]
    public void SnapshotReportsRemainingServiceForInterruptedAndActiveCustomers()
    {
        DiscreteEventSimulationEngine engine = CreateManual([new(1, 0, 10, 3), new(2, 2, 1, 1)]);
        Assert.True(engine.Step()); // C1 arrival and service start
        Assert.True(engine.Step()); // C2 arrival preempts C1
        SimulationStatistics snapshot = engine.GetSnapshot();

        CustomerResult interrupted = snapshot.CustomerResults.Single(c => c.Id == 1);
        CustomerResult active = snapshot.CustomerResults.Single(c => c.Id == 2);
        Assert.Equal(CustomerStatus.Preempted, interrupted.Status);
        Assert.Equal(8, interrupted.RemainingServiceTime, 10);
        Assert.Equal(1, active.RemainingServiceTime, 10);
        Assert.Null(interrupted.WaitingTime);
        Assert.Null(interrupted.TurnaroundTime);
    }

    [Fact]
    public void ObsoleteDepartureCannotCompleteResumedCustomerEarly()
    {
        var futureEvents = new NonCancellingFutureEventList();
        var engine = CreateManual([new(1, 0, 10, 3), new(2, 2, 2, 1)], futureEvents: futureEvents);
        SimulationStatistics stats = engine.RunToCompletion();

        Assert.Equal(12, stats.TotalSimulationTime, 10);
        Assert.Equal(12, stats.CustomerResults.Single(c => c.Id == 1).DepartureTime!.Value, 10);
        Assert.Contains(engine.Trace, t => t.Timestamp == 10 && t.Outcome == "StaleDepartureIgnored");
        Assert.Equal(10, stats.GanttSegments.Where(g => g.CustomerId == 1).Sum(g => g.Duration), 10);
    }

    [Fact]
    public void DepartureAtSameTimestampAsArrivalIsProcessedFirst()
    {
        DiscreteEventSimulationEngine engine = CreateManual([new(1, 0, 2, 2), new(2, 2, 1, 1)]);
        SimulationStatistics stats = engine.RunToCompletion();
        SimulationTraceRecord[] atTwo = engine.Trace.Where(t => t.Timestamp == 2).ToArray();

        Assert.Equal([SimulationEventType.Departure, SimulationEventType.Arrival], atTwo.Select(t => t.EventType));
        Assert.Equal(0, stats.CustomerResults.Single(c => c.Id == 2).ResponseTime!.Value, 10);
        Assert.Equal(0, stats.PreemptionCount);
    }

    [Fact]
    public void HorizonTruncatesInterruptedAndResumedServiceWithoutStartingAtHorizon()
    {
        SimulationStatistics interrupted = RunManual([new(1, 0, 10, 3), new(2, 2, 5, 1)], horizon: 4);
        Assert.Equal(0, interrupted.CompletedCustomers);
        Assert.Equal(8, interrupted.CustomerResults.Single(c => c.Id == 1).RemainingServiceTime, 10);
        Assert.Equal(3, interrupted.CustomerResults.Single(c => c.Id == 2).RemainingServiceTime, 10);
        Assert.Single(interrupted.GanttSegments, g => g.WasTruncated && g.CustomerId == 2);
        Assert.All(interrupted.PriorityStatistics, p =>
        {
            Assert.Equal(1, p.UnfinishedCustomers);
            Assert.Null(p.AverageWaitingTime);
            Assert.Null(p.AverageTurnaroundTime);
        });

        SimulationStatistics resumed = RunManual([new(1, 0, 6, 2), new(2, 2, 1, 1)], horizon: 5);
        Assert.Equal(2, resumed.CustomerResults.Single(c => c.Id == 1).RemainingServiceTime, 10);
        Assert.Contains(resumed.GanttSegments, g => g.CustomerId == 1 && g.StartTime == 3 && g.EndTime == 5 && g.WasTruncated);

        SimulationStatistics atEnd = RunManual([new(1, 0, 3, 1), new(2, 1, 4, 2)], horizon: 3);
        CustomerResult notStarted = atEnd.CustomerResults.Single(c => c.Id == 2);
        Assert.Null(notStarted.FirstServiceStartTime);
        Assert.Equal(4, notStarted.RemainingServiceTime, 10);
        Assert.DoesNotContain(atEnd.GanttSegments, g => g.CustomerId == 2);
    }

    [Fact]
    public void SeededStochasticPriorityRunsAreReproducibleWithExplicitWeights()
    {
        SimulationConfiguration configuration = new()
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            RandomSeed = 9102,
            MaxCustomers = 300,
            MaxSimulationTime = null,
            FirstArrivalAtTimeZero = false,
            PriorityProbabilities = new Dictionary<int, double> { [1] = .2, [2] = .3, [3] = .5 },
            ArrivalDistribution = new() { DistributionType = DistributionType.Exponential, Rate = 1.2 },
            ServiceDistribution = new() { DistributionType = DistributionType.Exponential, Rate = 1.7 }
        };

        SimulationStatistics first = Run(configuration);
        SimulationStatistics second = Run(configuration);
        Assert.Equal(first.CustomerResults, second.CustomerResults);
        Assert.Equal(first.GanttSegments, second.GanttSegments);
        Assert.Equal(first.PriorityStatistics, second.PriorityStatistics);
        Assert.All(first.CustomerResults, c => Assert.Contains(c.Priority, new[] { 1, 2, 3 }));
        Assert.True(first.PreemptionCount > 0);
    }

    [Fact]
    public void EqualPriorityCustomersMatchOrdinaryFcfsForIdenticalManualInputs()
    {
        ManualCustomerRecord[] input = [new(1, 0, 4, 2), new(2, 1, 2, 2), new(3, 1, 1, 2), new(4, 5, 3, 2)];
        SimulationStatistics fcfs = RunManual(input, SchedulingDiscipline.FirstComeFirstServed);
        SimulationStatistics priority = RunManual(input, SchedulingDiscipline.PreemptivePriority);

        Assert.Equal(fcfs.CustomerResults, priority.CustomerResults);
        Assert.Equal(fcfs.GanttSegments, priority.GanttSegments);
        Assert.Equal(fcfs.TimeWeightedAverageQueueLength, priority.TimeWeightedAverageQueueLength, 12);
        Assert.Equal(0, priority.PreemptionCount);
    }

    [Fact]
    public void PriorityWeightsMustBeExplicitlyValidAndMultiServerConfigurationsAreSupported()
    {
        new SimulationConfiguration
        {
            ModelType = QueueingModelType.MMC,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            ServerCount = 2,
            MaxCustomers = 10,
            MaxSimulationTime = null
        }.Validate();
        Assert.Throws<ArgumentException>(() => new SimulationConfiguration
        {
            Discipline = SchedulingDiscipline.PreemptivePriority,
            PriorityProbabilities = new Dictionary<int, double> { [1] = .7, [2] = .2 },
            MaxCustomers = 10,
            MaxSimulationTime = null
        }.Validate());
        new SimulationConfiguration
        {
            ModelType = QueueingModelType.MGC,
            ServerCount = 3,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            ArrivalDistribution = new() { DistributionType = DistributionType.Exponential, Rate = .1 },
            ServiceDistribution = new() { DistributionType = DistributionType.Uniform, Minimum = 1, Maximum = 2 },
            MaxCustomers = 10,
            MaxSimulationTime = null
        }.Validate();
    }

    [Fact]
    public void ResultsAreReadOnlyAndRemainStableAcrossEngineReset()
    {
        DiscreteEventSimulationEngine engine = CreateManual(ReferenceCustomers);
        SimulationStatistics first = engine.RunToCompletion();
        CustomerResult[] savedCustomers = first.CustomerResults.ToArray();
        PriorityStatistics[] savedPriorities = first.PriorityStatistics.ToArray();
        Assert.Throws<NotSupportedException>(() => ((IList<CustomerResult>)first.CustomerResults).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<GanttSegment>)first.GanttSegments).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<PriorityStatistics>)first.PriorityStatistics).Clear());

        engine.Initialize(Configuration([new(9, 0, 1, 1)]));
        SimulationStatistics second = engine.RunToCompletion();
        Assert.Single(second.CustomerResults);
        Assert.Equal(savedCustomers, first.CustomerResults);
        Assert.Equal(savedPriorities, first.PriorityStatistics);
        Assert.Equal(4, first.CustomerResults.Count);
        AssertConservation(first);
    }

    private static void AssertPriority(SimulationStatistics stats, int priority, int admitted, int completed,
        int unfinished, double waiting, double response, double turnaround, int preemptions)
    {
        PriorityStatistics result = stats.PriorityStatistics.Single(p => p.Priority == priority);
        Assert.Equal(admitted, result.AdmittedCustomers);
        Assert.Equal(completed, result.CompletedCustomers);
        Assert.Equal(unfinished, result.UnfinishedCustomers);
        Assert.Equal(waiting, result.AverageWaitingTime!.Value, 10);
        Assert.Equal(response, result.AverageResponseTime!.Value, 10);
        Assert.Equal(turnaround, result.AverageTurnaroundTime!.Value, 10);
        Assert.Equal(preemptions, result.TotalPreemptions);
    }

    private static void AssertConservation(SimulationStatistics stats)
    {
        foreach (CustomerResult customer in stats.CustomerResults.Where(c => c.Status == CustomerStatus.Completed))
        {
            Assert.Equal(customer.RequiredServiceDuration,
                stats.GanttSegments.Where(g => g.CustomerId == customer.Id).Sum(g => g.Duration), 9);
            Assert.Equal(customer.DepartureTime!.Value - customer.ArrivalTime,
                customer.WaitingTime!.Value + customer.RequiredServiceDuration, 9);
            Assert.Equal(customer.FirstServiceStartTime!.Value - customer.ArrivalTime,
                customer.ResponseTime!.Value, 10);
        }
    }

    private static SimulationStatistics RunManual(IEnumerable<ManualCustomerRecord> customers,
        SchedulingDiscipline discipline = SchedulingDiscipline.PreemptivePriority, double? horizon = null) =>
        CreateManual(customers, discipline, horizon).RunToCompletion();

    private static DiscreteEventSimulationEngine CreateManual(IEnumerable<ManualCustomerRecord> customers,
        SchedulingDiscipline discipline = SchedulingDiscipline.PreemptivePriority, double? horizon = null,
        IFutureEventList? futureEvents = null)
    {
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), futureEvents ?? new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(Configuration(customers, discipline, horizon));
        return engine;
    }

    private static SimulationConfiguration Configuration(IEnumerable<ManualCustomerRecord> customers,
        SchedulingDiscipline discipline = SchedulingDiscipline.PreemptivePriority, double? horizon = null) => new()
    {
        ModelType = QueueingModelType.MM1,
        ServerCount = 1,
        Discipline = discipline,
        ManualCustomers = new ManualCustomerDataset(customers),
        MaxCustomers = null,
        MaxSimulationTime = horizon,
        ArrivalDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = 1 },
        ServiceDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = 1 }
    };

    private static SimulationStatistics Run(SimulationConfiguration configuration)
    {
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(configuration);
        return engine.RunToCompletion();
    }

    private sealed class NonCancellingFutureEventList : IFutureEventList
    {
        private readonly FutureEventList _inner = new();
        public int Count => _inner.Count;
        public bool IsEmpty => _inner.IsEmpty;
        public void Enqueue(SimulationEvent simulationEvent) => _inner.Enqueue(simulationEvent);
        public SimulationEvent DequeueNext() => _inner.DequeueNext();
        public SimulationEvent? PeekNext() => _inner.PeekNext();
        public bool RemoveWhere(Predicate<SimulationEvent> predicate) => false;
        public IReadOnlyList<SimulationEvent> GetOrderedEvents() => _inner.GetOrderedEvents();
        public void Clear() => _inner.Clear();
    }
}
