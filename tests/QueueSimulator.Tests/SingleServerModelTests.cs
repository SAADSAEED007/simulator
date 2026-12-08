using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class SingleServerModelTests
{
    [Fact]
    public void StochasticMm1Mg1AndGg1RunsUseConfiguredDistributionsAndMatchFcfsOracle()
    {
        var configurations = new[]
        {
            new SimulationConfiguration
            {
                ModelType = QueueingModelType.MM1,
                FirstArrivalAtTimeZero = false,
                MaxCustomers = 100,
                MaxSimulationTime = null,
                ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1.2 },
                ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1.5 }
            },
            new SimulationConfiguration
            {
                ModelType = QueueingModelType.MG1,
                FirstArrivalAtTimeZero = false,
                MaxCustomers = 100,
                MaxSimulationTime = null,
                ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1.2 },
                ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Uniform, Minimum = 0.5, Maximum = 1.5 }
            },
            new SimulationConfiguration
            {
                ModelType = QueueingModelType.GG1,
                FirstArrivalAtTimeZero = false,
                MaxCustomers = 100,
                MaxSimulationTime = null,
                ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Gamma, Mean = 1.0, Variance = 0.5 },
                ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Normal, Mean = 0.6, StandardDeviation = 0.2 }
            }
        };

        foreach (SimulationConfiguration configuration in configurations)
        {
            var engine = new DiscreteEventSimulationEngine(
                new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
            engine.Initialize(configuration);
            SimulationStatistics stats = engine.RunToCompletion();

            Assert.Equal(100, stats.TotalArrivals);
            Assert.Equal(100, stats.CompletedCustomers);
            Assert.All(stats.CustomerResults, customer =>
            {
                Assert.Equal(CustomerStatus.Completed, customer.Status);
                Assert.True(customer.RequiredServiceDuration > 0);
                Assert.True(customer.DepartureTime >= customer.ArrivalTime);
            });
            AssertFcfsOracle(stats.CustomerResults);
        }
    }

    [Fact]
    public void SameSeedProducesIdenticalSingleServerCustomerResults()
    {
        SimulationConfiguration configuration = new()
        {
            ModelType = QueueingModelType.MG1,
            RandomSeed = 2024,
            FirstArrivalAtTimeZero = false,
            MaxCustomers = 50,
            MaxSimulationTime = null,
            ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1 },
            ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Gamma, Mean = 0.75, Variance = 0.2 }
        };

        SimulationStatistics first = Run(configuration);
        SimulationStatistics second = Run(configuration);

        Assert.Equal(first.CustomerResults, second.CustomerResults);
        Assert.Equal(first.GanttSegments, second.GanttSegments);
        Assert.Equal(first.TimeWeightedAverageQueueLength, second.TimeWeightedAverageQueueLength, 12);
    }

    [Fact]
    public void IndependentMm1AndMg1ReferenceValuesAreNotConfused()
    {
        double mm1Rho = 0.1 / 0.125;
        double mm1Lq = mm1Rho * mm1Rho / (1 - mm1Rho);
        double mm1Wq = mm1Lq / 0.1;

        Assert.Equal(0.8, mm1Rho, 10);
        Assert.Equal(3.2, mm1Lq, 10);
        Assert.Equal(32, mm1Wq, 10);

        double serviceMean = 8;
        double serviceVariance = 1.0 / 3.0;
        double rho = 0.1 * serviceMean;
        double secondMoment = serviceVariance + serviceMean * serviceMean;
        double mg1Wq = 0.1 * secondMoment / (2 * (1 - rho));

        Assert.Equal(0.8, rho, 10);
        Assert.Equal(16.083333333333, mg1Wq, 9);
    }

    private static SimulationStatistics Run(SimulationConfiguration configuration)
    {
        var engine = new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(configuration);
        return engine.RunToCompletion();
    }

    private static void AssertFcfsOracle(IReadOnlyList<CustomerResult> customers)
    {
        double previousDeparture = 0;
        foreach (CustomerResult customer in customers.OrderBy(c => c.ArrivalTime).ThenBy(c => c.Id))
        {
            double expectedStart = Math.Max(customer.ArrivalTime, previousDeparture);
            double expectedDeparture = expectedStart + customer.RequiredServiceDuration;
            Assert.Equal(expectedStart, customer.FirstServiceStartTime!.Value, 10);
            Assert.Equal(expectedDeparture, customer.DepartureTime!.Value, 10);
            Assert.Equal(expectedStart - customer.ArrivalTime, customer.WaitingTime!.Value, 10);
            Assert.Equal(expectedStart - customer.ArrivalTime, customer.ResponseTime!.Value, 10);
            Assert.Equal(expectedDeparture - customer.ArrivalTime, customer.TurnaroundTime!.Value, 10);
            previousDeparture = expectedDeparture;
        }
    }
}
