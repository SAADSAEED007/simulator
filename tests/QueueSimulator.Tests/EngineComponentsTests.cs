using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Random;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class EngineComponentsTests
{
    [Fact]
    public void SimulationClock_BackwardAdvancement_Throws()
    {
        var clock = new SimulationClock();
        clock.AdvanceTo(10.0);

        Assert.Throws<InvalidOperationException>(() => clock.AdvanceTo(9.5));
    }

    [Fact]
    public void SeededRandomSource_SameSeed_ProducesIdenticalSequence()
    {
        var rng1 = new SeededRandomSource(12345);
        var rng2 = new SeededRandomSource(12345);

        for (int i = 0; i < 20; i++)
        {
            Assert.Equal(rng1.NextDouble(), rng2.NextDouble());
        }
    }

    [Fact]
    public void SeededRandomSource_InvalidIntegerRangeThrows()
    {
        var random = new SeededRandomSource(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(2, 2));
    }

    [Fact]
    public void SimulationClock_InitialEqualAndInvalidAdvancementBehaveCorrectly()
    {
        var clock = new SimulationClock();

        Assert.Equal(0, clock.CurrentTime);
        clock.AdvanceTo(0);
        clock.AdvanceTo(2.5);
        clock.AdvanceTo(2.5);
        Assert.Equal(2.5, clock.CurrentTime);
        Assert.Throws<InvalidOperationException>(() => clock.AdvanceTo(1.5));
        Assert.Equal(2.5, clock.CurrentTime);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.AdvanceTo(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.AdvanceTo(double.PositiveInfinity));
        var zeroClock = new SimulationClock();
        Assert.Throws<InvalidOperationException>(() => zeroClock.AdvanceTo(-1));
        Assert.Equal(0, zeroClock.CurrentTime);
        clock.Reset();
        Assert.Equal(0, clock.CurrentTime);
    }

    [Fact]
    public void CustomerQueue_PriorityDiscipline_OrdersByPriorityThenArrivalSequence()
    {
        var queue = new CustomerQueue(SchedulingDiscipline.NonPreemptivePriority);

        queue.Enqueue(new Customer(1, arrivalTime: 1.0, serviceDuration: 2.0, priority: 2));
        queue.Enqueue(new Customer(2, arrivalTime: 2.0, serviceDuration: 2.0, priority: 1));
        queue.Enqueue(new Customer(3, arrivalTime: 3.0, serviceDuration: 2.0, priority: 1));

        Assert.Equal(2, queue.Dequeue().Id);
        Assert.Equal(3, queue.Dequeue().Id);
        Assert.Equal(1, queue.Dequeue().Id);
    }

    [Fact]
    public void DiscreteEventSimulationEngine_SameSeed_ProducesDeterministicResults()
    {
        var config = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.FirstComeFirstServed,
            RandomSeed = 99,
            MaxSimulationTime = 50.0,
            ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 0.8 },
            ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1.0 }
        };

        SimulationStatistics run1 = RunSingle(config);
        SimulationStatistics run2 = RunSingle(config);

        Assert.True(run1.TotalArrivals > 0);
        Assert.Equal(run1.TotalArrivals, run2.TotalArrivals);
        Assert.Equal(run1.CompletedCustomers, run2.CompletedCustomers);
        Assert.Equal(run1.AverageWaitingTime, run2.AverageWaitingTime, precision: 10);
        Assert.Equal(run1.AverageTurnaroundTime, run2.AverageTurnaroundTime, precision: 10);
        Assert.Equal(run1.TimeWeightedAverageQueueLength, run2.TimeWeightedAverageQueueLength, precision: 10);
    }

    private static SimulationStatistics RunSingle(SimulationConfiguration config)
    {
        var engine = new DiscreteEventSimulationEngine(
            new SimulationClock(),
            new FutureEventList(),
            new CustomerQueue(),
            new ServerPool(),
            new StatisticsCollector());

        engine.Initialize(config);
        return engine.RunToCompletion();
    }
}

