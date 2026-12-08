using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class ModelDisciplineDistributionMatrixTests
{
    private static readonly DistributionType[] ConcreteTypes =
    [
        DistributionType.Exponential, DistributionType.Deterministic, DistributionType.Uniform,
        DistributionType.Normal, DistributionType.Gamma, DistributionType.Erlang, DistributionType.Empirical
    ];

    private static readonly DistributionType[] GeneralArrivalTypes =
        [.. ConcreteTypes, DistributionType.Poisson];

    public static IEnumerable<object[]> CompatibleConfigurations()
    {
        foreach (QueueingModelType model in Enum.GetValues<QueueingModelType>())
        {
            bool generalArrival = model is QueueingModelType.GG1 or QueueingModelType.GGC;
            bool generalService = model is QueueingModelType.MG1 or QueueingModelType.MGC or QueueingModelType.GG1 or QueueingModelType.GGC;
            IEnumerable<DistributionType> arrivals = generalArrival ? GeneralArrivalTypes : new[] { DistributionType.Exponential };
            IEnumerable<DistributionType> services = generalService ? ConcreteTypes : new[] { DistributionType.Exponential };
            foreach (SchedulingDiscipline discipline in new[] { SchedulingDiscipline.FirstComeFirstServed, SchedulingDiscipline.PreemptivePriority })
            foreach (DistributionType arrival in arrivals)
            foreach (DistributionType service in services)
                yield return [model, discipline, arrival, service];
        }
    }

    [Fact]
    public void DiscretePoissonIsAcceptedOnlyForGeneralArrivalModelsAndNeverForService()
    {
        foreach (QueueingModelType model in new[] { QueueingModelType.GG1, QueueingModelType.GGC })
        foreach (SchedulingDiscipline discipline in new[]
                 { SchedulingDiscipline.FirstComeFirstServed, SchedulingDiscipline.PreemptivePriority })
        {
            var config = new SimulationConfiguration
            {
                ModelType = model,
                ServerCount = model == QueueingModelType.GG1 ? 1 : 2,
                Discipline = discipline,
                MaxCustomers = 8,
                MaxSimulationTime = null,
                PriorityProbabilities = new Dictionary<int, double> { [1] = .5, [2] = .5 },
                ArrivalDistribution = new() { DistributionType = DistributionType.Poisson, PoissonLambda = 1.8 },
                ServiceDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = .5 }
            };

            config.Validate();
            Assert.Equal(8, Run(config).TotalArrivals);

            SimulationConfiguration poissonService = new()
            {
                ModelType = config.ModelType,
                ServerCount = config.ServerCount,
                Discipline = config.Discipline,
                MaxCustomers = config.MaxCustomers,
                MaxSimulationTime = config.MaxSimulationTime,
                PriorityProbabilities = config.PriorityProbabilities,
                ArrivalDistribution = config.ArrivalDistribution,
                ServiceDistribution = new() { DistributionType = DistributionType.Poisson }
            };
            Assert.Throws<ArgumentException>(() => poissonService.Validate());
        }

        foreach (QueueingModelType model in new[] { QueueingModelType.MM1, QueueingModelType.MG1, QueueingModelType.MMC, QueueingModelType.MGC })
        {
            int servers = model is QueueingModelType.MMC or QueueingModelType.MGC ? 2 : 1;
            var config = new SimulationConfiguration
            {
                ModelType = model,
                ServerCount = servers,
                MaxCustomers = 3,
                ArrivalDistribution = new() { DistributionType = DistributionType.Poisson },
                ServiceDistribution = new() { DistributionType = DistributionType.Exponential, Rate = 1 }
            };
            Assert.Throws<ArgumentException>(() => config.Validate());
        }
    }

    [Fact]
    public void ZeroIntervalsCreateSimultaneousFcfsArrivalsAndPreserveZeroStatistics()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.FirstComeFirstServed,
            MaxCustomers = 4,
            MaxSimulationTime = null,
            ArrivalDistribution = new() { DistributionType = DistributionType.Poisson, PoissonLambda = 1.8 },
            ServiceDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = 1 }
        };
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector(),
            arrivalSampler: new SequenceSampler(0));

        engine.Initialize(configuration);
        SimulationStatistics result = engine.RunToCompletion();

        Assert.Equal(new[] { 0d, 0d, 0d, 0d }, result.CustomerResults.Select(customer => customer.ArrivalTime));
        Assert.Equal(new double?[] { null, 0, 0, 0 }, result.CustomerResults.Select(customer => customer.InterarrivalTime));
        Assert.Equal(0, result.AverageInterarrivalTime);
        Assert.Equal(new[] { 1, 2, 3, 4 }, result.GanttSegments.Select(segment => segment.CustomerId));
        Assert.Equal(4, result.TotalArrivals);
        Assert.Equal(4, result.CompletedCustomers);
    }

    [Fact]
    public void SimultaneousPoissonPriorityArrivalCanPreemptAndResumeService()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            RandomSeed = 2,
            PriorityProbabilities = new Dictionary<int, double> { [1] = .5, [2] = .5 },
            MaxCustomers = 2,
            MaxSimulationTime = null,
            ArrivalDistribution = new() { DistributionType = DistributionType.Poisson, PoissonLambda = .001 },
            ServiceDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = 2 }
        };
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector());

        engine.Initialize(configuration);
        SimulationStatistics result = engine.RunToCompletion();

        Assert.Equal(new[] { 0d, 0d }, result.CustomerResults.Select(customer => customer.ArrivalTime));
        Assert.Equal(1, result.PreemptionCount);
        Assert.Equal(1, result.CustomerResults.Single(customer => customer.Id == 1).PreemptionCount);
        Assert.Equal(new[] { (1, 0d, 0d, true), (2, 0d, 2d, false), (1, 2d, 4d, false) },
            result.GanttSegments.Select(segment => (segment.CustomerId, segment.StartTime, segment.EndTime, segment.WasPreempted)));
    }

    [Fact]
    public void ZeroIntervalsStillAllowHorizonTerminationAndRecordArrivalGaps()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ServerCount = 1,
            MaxCustomers = null,
            MaxSimulationTime = 1.5,
            ArrivalDistribution = new() { DistributionType = DistributionType.Poisson, PoissonLambda = 1.8 },
            ServiceDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = .25 }
        };
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector(),
            arrivalSampler: new SequenceSampler(0, 0, 1, 1));

        engine.Initialize(configuration);
        SimulationStatistics result = engine.RunToCompletion();

        Assert.Equal(SimulationTerminationReason.MaximumSimulationTimeReached, engine.TerminationReason);
        Assert.Equal(1.5, result.TotalSimulationTime);
        Assert.Equal(4, result.TotalArrivals);
        Assert.Equal(new double?[] { null, 0, 0, 1 }, result.CustomerResults.Select(customer => customer.InterarrivalTime));
    }

    [Fact]
    public void PositiveIntervalThatCannotAdvanceLargeClockIsRejectedInsteadOfLooping()
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ServerCount = 1,
            MaxCustomers = 3,
            MaxSimulationTime = null,
            ArrivalDistribution = new() { DistributionType = DistributionType.Poisson, PoissonLambda = 1.8 },
            ServiceDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = 1 }
        };
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector(),
            arrivalSampler: new SequenceSampler(1, double.Epsilon));

        engine.Initialize(configuration);

        Assert.Throws<InvalidOperationException>(() => engine.RunToCompletion());
    }

    [Theory]
    [MemberData(nameof(CompatibleConfigurations))]
    public void EveryCompatibleModelDisciplineAndDistributionCombinationRunsReproducibly(
        QueueingModelType model, SchedulingDiscipline discipline, DistributionType arrivalType, DistributionType serviceType)
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = model,
            ServerCount = IsSingleServer(model) ? 1 : 3,
            Discipline = discipline,
            RandomSeed = 64021,
            FirstArrivalAtTimeZero = false,
            MaxCustomers = 12,
            MaxSimulationTime = null,
            PriorityProbabilities = new Dictionary<int, double> { [1] = .35, [2] = .65 },
            ArrivalDistribution = CreateDistribution(arrivalType, isArrival: true),
            ServiceDistribution = CreateDistribution(serviceType, isArrival: false)
        };

        configuration.Validate();
        SimulationStatistics first = Run(configuration);
        SimulationStatistics second = Run(configuration);

        Assert.Equal(12, first.TotalArrivals);
        Assert.Equal(12, first.CompletedCustomers);
        Assert.Equal(first.TotalArrivals, first.CustomerResults.Count);
        Assert.Equal(configuration.ServerCount, first.ServerResults.Count);
        Assert.Equal(first.CustomerResults, second.CustomerResults);
        Assert.Equal(first.GanttSegments, second.GanttSegments);
        Assert.Equal(first.ServerResults.Select(server =>
                (server.ServerId, server.CompletedCustomers, server.BusyTime, server.IdleTime, server.Utilization, server.IsBusyAtObservationEnd)),
            second.ServerResults.Select(server =>
                (server.ServerId, server.CompletedCustomers, server.BusyTime, server.IdleTime, server.Utilization, server.IsBusyAtObservationEnd)));
        Assert.Equal(first.ServerResults.SelectMany(server => server.ServiceSegments),
            second.ServerResults.SelectMany(server => server.ServiceSegments));
        Assert.Equal(first.PriorityStatistics, second.PriorityStatistics);
        Assert.True(double.IsFinite(first.TotalSimulationTime) && first.TotalSimulationTime > 0);
        Assert.All(new[] { first.AverageWaitingTime, first.AverageResponseTime, first.AverageTurnaroundTime,
            first.AverageRequiredServiceDuration, first.TimeWeightedAverageQueueLength,
            first.TimeWeightedAverageNumberInSystem, first.OverallCapacityUtilization },
            value => Assert.True(double.IsFinite(value) && value >= 0));
        Assert.InRange(first.OverallCapacityUtilization, 0, 1);

        foreach (CustomerResult customer in first.CustomerResults)
        {
            Assert.True(double.IsFinite(customer.RequiredServiceDuration) && customer.RequiredServiceDuration > 0);
            Assert.Equal(0, customer.RemainingServiceTime, 10);
            Assert.True(customer.WaitingTime is double waiting && double.IsFinite(waiting) && waiting >= 0);
            Assert.True(customer.ResponseTime is double response && double.IsFinite(response) && response >= 0);
            Assert.True(customer.TurnaroundTime is double turnaround && double.IsFinite(turnaround) && turnaround >= 0);
            Assert.Equal(customer.RequiredServiceDuration,
                first.GanttSegments.Where(segment => segment.CustomerId == customer.Id).Sum(segment => segment.Duration), 9);
        }

        Assert.Equal(first.CompletedCustomers, first.ServerResults.Sum(server => server.CompletedCustomers));
        Assert.Equal(first.ObservedBusyTime, first.ServerResults.Sum(server => server.BusyTime), 9);
        Assert.Equal(configuration.ServerCount * first.TotalSimulationTime - first.ObservedBusyTime,
            first.ObservedIdleTime, 8);
        Assert.All(first.ServerResults, server =>
        {
            Assert.InRange(server.Utilization, 0, 1);
            Assert.True(double.IsFinite(server.BusyTime) && server.BusyTime >= 0);
            Assert.True(double.IsFinite(server.IdleTime) && server.IdleTime >= 0);
            GanttSegment[] intervals = server.ServiceSegments.OrderBy(segment => segment.StartTime).ToArray();
            for (int index = 1; index < intervals.Length; index++)
                Assert.True(intervals[index - 1].EndTime <= intervals[index].StartTime);
        });
    }

    [Theory]
    [InlineData(QueueingModelType.MG1, 1)]
    [InlineData(QueueingModelType.GG1, 1)]
    [InlineData(QueueingModelType.MMC, 2)]
    [InlineData(QueueingModelType.GGC, 2)]
    public void ControlledPriorityScenarioPreemptsAndPreservesServiceForEachModel(QueueingModelType model, int servers)
    {
        ManualCustomerRecord[] customers = servers == 1
            ? [new(1, 0, 10, 3), new(2, 1, 1, 1), new(3, 2, 1, 2)]
            : [new(1, 0, 10, 3), new(2, 0, 8, 2), new(3, 1, 1, 1)];
        var configuration = new SimulationConfiguration
        {
            ModelType = model,
            ServerCount = servers,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            ManualCustomers = new ManualCustomerDataset(customers),
            MaxSimulationTime = null,
            MaxCustomers = null,
            PriorityProbabilities = null!
        };

        SimulationStatistics result = Run(configuration);

        Assert.Equal(customers.Length, result.CompletedCustomers);
        Assert.True(result.PreemptionCount > 0);
        Assert.Equal(result.CompletedCustomers, result.ServerResults.Sum(server => server.CompletedCustomers));
        foreach (CustomerResult customer in result.CustomerResults)
        {
            Assert.Equal(customer.RequiredServiceDuration,
                result.GanttSegments.Where(segment => segment.CustomerId == customer.Id).Sum(segment => segment.Duration), 10);
            Assert.Equal(customer.RequiredServiceDuration, customer.TurnaroundTime!.Value - customer.WaitingTime!.Value, 10);
        }
        foreach (IGrouping<int, GanttSegment> serverIntervals in result.GanttSegments.GroupBy(segment => segment.ServerId))
        {
            GanttSegment[] ordered = serverIntervals.OrderBy(segment => segment.StartTime).ToArray();
            for (int index = 1; index < ordered.Length; index++)
                Assert.True(ordered[index - 1].EndTime <= ordered[index].StartTime);
        }
    }

    [Theory]
    [InlineData(SchedulingDiscipline.FirstComeFirstServed)]
    [InlineData(SchedulingDiscipline.PreemptivePriority)]
    public void OverloadedFiniteStochasticRunStillDrainsCleanly(SchedulingDiscipline discipline)
    {
        var configuration = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MM1,
            Discipline = discipline,
            RandomSeed = 601,
            FirstArrivalAtTimeZero = false,
            MaxCustomers = 30,
            MaxSimulationTime = null,
            PriorityProbabilities = new Dictionary<int, double> { [1] = .5, [2] = .5 },
            ArrivalDistribution = new() { DistributionType = DistributionType.Exponential, Rate = 2 },
            ServiceDistribution = new() { DistributionType = DistributionType.Exponential, Rate = 1 }
        };

        configuration.Validate();
        SimulationStatistics result = Run(configuration);

        Assert.Equal(30, result.TotalArrivals);
        Assert.Equal(30, result.CompletedCustomers);
        Assert.True(double.IsFinite(result.TotalSimulationTime));
        Assert.All(result.CustomerResults, customer => Assert.True(customer.WaitingTime >= 0));
    }

    private static bool IsSingleServer(QueueingModelType model) =>
        model is QueueingModelType.MM1 or QueueingModelType.MG1 or QueueingModelType.GG1;

    private static DistributionConfiguration CreateDistribution(DistributionType type, bool isArrival) => type switch
    {
        DistributionType.Exponential => new() { DistributionType = type, Rate = isArrival ? 4 : 2 },
        DistributionType.Deterministic => new() { DistributionType = type, Mean = isArrival ? .25 : .5 },
        DistributionType.Uniform => new() { DistributionType = type, Minimum = isArrival ? .2 : .4, Maximum = isArrival ? .3 : .6 },
        DistributionType.Normal => new() { DistributionType = type, Mean = isArrival ? .25 : .5, StandardDeviation = isArrival ? .02 : .03 },
        DistributionType.Gamma => new() { DistributionType = type, Mean = isArrival ? .25 : .5, Variance = isArrival ? .03 : .05 },
        DistributionType.Erlang => new() { DistributionType = type, Shape = 2, Rate = isArrival ? 8 : 4 },
        DistributionType.Poisson => new() { DistributionType = type, PoissonLambda = 1.8 },
        DistributionType.Empirical => new() { DistributionType = type, Observations = isArrival ? [.2, .3] : [.4, .6] },
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    private static SimulationStatistics Run(SimulationConfiguration configuration)
    {
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(configuration);
        return engine.RunToCompletion();
    }

    private sealed class SequenceSampler(params double[] values) : IDistributionSampler
    {
        private readonly Queue<double> _values = new(values);
        private double _last = values[^1];

        public DistributionType DistributionType => DistributionType.Poisson;
        public DistributionMoments Moments => new(1.8, 1.8);

        public double Sample(IRandomSource randomSource)
        {
            if (_values.Count > 0) _last = _values.Dequeue();
            return _last;
        }
    }
}
