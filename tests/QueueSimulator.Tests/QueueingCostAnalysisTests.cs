using Microsoft.Extensions.DependencyInjection;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.DependencyInjection;

namespace QueueSimulator.Tests;

public sealed class QueueingCostAnalysisTests
{
    private readonly QueueingAnalysisService _theory = new();
    private readonly QueueingCostAnalysisService _costs;

    public QueueingCostAnalysisTests() => _costs = new QueueingCostAnalysisService(_theory);

    [Fact]
    public void CourseHelpDeskReferenceMatchesIndependentErlangCAndChoosesTwoServers()
    {
        // Independent test oracle for M/M/C: calculate P0, Erlang-C P(wait), and Lq directly.
        double lambda = 8;
        double mu = 10;
        double offeredLoad = lambda / mu;
        double rho1 = lambda / mu;
        double lq1 = rho1 * rho1 / (1 - rho1);
        double p0ForTwo = 1 / (1 + offeredLoad + Math.Pow(offeredLoad, 2) / (2 * (1 - lambda / (2 * mu))));
        double pWaitForTwo = Math.Pow(offeredLoad, 2) / (2 * (1 - lambda / (2 * mu))) * p0ForTwo;
        double lq2 = pWaitForTwo * (lambda / (2 * mu)) / (1 - lambda / (2 * mu));
        Assert.Equal(3.2, lq1, 12);
        Assert.Equal(16d / 105, lq2, 12);

        QueueCostOptimizationResult result = _costs.Optimize(new QueueCostOptimizationRequest(
            HelpDesk(), [1, 2, 3, 4, 5], HelpDeskCosts()));

        QueueCostCandidateResult one = Assert.Single(result.Candidates, row => row.ServerCount == 1);
        QueueCostCandidateResult two = Assert.Single(result.Candidates, row => row.ServerCount == 2);
        AssertValue(.8, one.OfferedTrafficIntensity, 12);
        AssertValue(lq1, one.MeanQueueLength, 12);
        Assert.Equal(250, one.OperatingCostRate, 12);
        AssertValue(3200, one.CustomerDelayCostRate, 10);
        AssertValue(3450, one.TotalCostRate, 10);
        AssertValue(.4, two.OfferedTrafficIntensity, 12);
        AssertValue(lq2, two.MeanQueueLength, 12);
        Assert.Equal(500, two.OperatingCostRate, 12);
        AssertValue(1000 * lq2, two.CustomerDelayCostRate, 10);
        AssertValue(500 + 1000 * lq2, two.TotalCostRate, 10);
        Assert.Equal(2, Assert.Single(result.MinimumCostServerCounts));
        AssertValue(500 + 1000 * lq2, result.MinimumCostRate, 10);
        Assert.All(result.Candidates.Where(row => row.ServerCount >= 3), row =>
        {
            Assert.True(row.OperatingCostRate >= 750);
            Assert.True(row.TotalCostRate > result.MinimumCostRate);
        });
        Assert.Contains("not a global optimum", result.SearchScope, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TimeInSystemModeUsesLAndChargesOneCustomerCostBasis()
    {
        QueueCostParameters costs = HelpDeskCosts() with
        {
            CostMode = QueueCostMode.TimeInSystem,
            TimeInSystemCostPerCustomerTimeUnit = 1000
        };
        QueueCostOptimizationResult result = _costs.Optimize(new QueueCostOptimizationRequest(HelpDesk(), [1, 2], costs));
        QueueCostCandidateResult one = result.Candidates[0];
        QueueCostCandidateResult two = result.Candidates[1];

        AssertValue(.5, one.MeanTimeInSystem, 12);
        AssertValue(4250, one.TotalCostRate, 10);
        AssertValue(16d / 105 + .8, two.MeanNumberInSystem, 12);
        AssertValue(500 + 1000 * (16d / 105 + .8), two.TotalCostRate, 10);
        Assert.Equal(2, Assert.Single(result.MinimumCostServerCounts));
    }

    [Fact]
    public void FiniteRunCostsUseObservedAreasAndSelectedModeOnly()
    {
        var statistics = new SimulationStatistics
        {
            TotalSimulationTime = 10,
            TimeWeightedAverageQueueLength = 2,
            TimeWeightedAverageNumberInSystem = 5
        };
        QueueCostParameters queueMode = HelpDeskCosts() with { TimeInSystemCostPerCustomerTimeUnit = 1000 };
        ObservedQueueCostResult queued = _costs.CalculateObservedCost(statistics, 2, queueMode);
        Assert.Equal(20, queued.QueueArea, 12);
        Assert.Equal(50, queued.SystemArea, 12);
        Assert.Equal(5000, queued.ObservedOperatingCost, 12);
        Assert.Equal(20000, queued.ObservedQueueWaitingCost, 12);
        Assert.Equal(1000 * 50, queued.ObservedTimeInSystemCost, 12);
        Assert.Equal(20000, queued.ApplicableCustomerCost, 12);
        Assert.Equal(25000, queued.TotalAccumulatedCost, 12);
        AssertValue(2500, queued.AverageTotalCostRate, 12);

        ObservedQueueCostResult inSystem = _costs.CalculateObservedCost(statistics, 2,
            queueMode with { CostMode = QueueCostMode.TimeInSystem });
        Assert.Equal(55000, inSystem.TotalAccumulatedCost, 12);

        ObservedQueueCostResult zeroDuration = _costs.CalculateObservedCost(
            new SimulationStatistics(), 2, queueMode);
        Assert.Equal(0, zeroDuration.TotalAccumulatedCost);
        Assert.Null(zeroDuration.AverageTotalCostRate);
    }

    [Fact]
    public void CriticalAndOverloadedCandidatesHaveUnavailableDelayAndTotalCosts()
    {
        SimulationConfiguration overloaded = Copy(HelpDesk(), model: QueueingModelType.MMC,
            arrival: Exponential(12), service: Exponential(10), servers: 1);
        QueueCostOptimizationResult result = _costs.Optimize(new QueueCostOptimizationRequest(
            overloaded, [1, 2], HelpDeskCosts()));
        QueueCostCandidateResult one = result.Candidates[0];

        Assert.Equal(QueueStabilityStatus.Overloaded, one.Stability);
        Assert.Equal(250, one.OperatingCostRate);
        Assert.Null(one.CustomerDelayCostRate);
        Assert.Null(one.TotalCostRate);
        Assert.False(one.IsOptimizationEligible);
        Assert.Contains(one.Warnings, warning => warning.Contains("Excluded", StringComparison.Ordinal));
        Assert.Equal(2, Assert.Single(result.MinimumCostServerCounts));
    }

    [Fact]
    public void ZeroCostsProduceExplicitTieAcrossAllStableCandidates()
    {
        QueueCostParameters zero = HelpDeskCosts() with
        {
            ServerOperatingCostPerServerTimeUnit = 0,
            QueueWaitingCostPerCustomerTimeUnit = 0,
            TimeInSystemCostPerCustomerTimeUnit = 0
        };
        QueueCostOptimizationResult result = _costs.Optimize(new QueueCostOptimizationRequest(HelpDesk(), [1, 2, 3, 4, 5], zero));

        Assert.Equal(0, result.MinimumCostRate);
        Assert.Equal([1, 2, 3, 4, 5], result.MinimumCostServerCounts);
        Assert.Contains("Equal-cost minimum", result.Summary);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidCostRatesAreRejected(double invalid)
    {
        QueueCostParameters costs = HelpDeskCosts() with { QueueWaitingCostPerCustomerTimeUnit = invalid };
        Assert.Throws<ArgumentOutOfRangeException>(() => _costs.Optimize(
            new QueueCostOptimizationRequest(HelpDesk(), [1, 2], costs)));
    }

    [Fact]
    public void ZeroCostInputsAreValidAndUnitMismatchIsRejected()
    {
        QueueCostParameters zero = HelpDeskCosts() with
        {
            ServerOperatingCostPerServerTimeUnit = 0,
            QueueWaitingCostPerCustomerTimeUnit = 0,
            TimeInSystemCostPerCustomerTimeUnit = 0
        };
        Assert.Equal(0, _costs.Optimize(new QueueCostOptimizationRequest(HelpDesk(), [2], zero)).MinimumCostRate);
        Assert.Throws<ArgumentException>(() => _costs.Optimize(new QueueCostOptimizationRequest(
            HelpDesk(), [1], zero with { TimeUnitLabel = "Minutes" })));
    }

    [Fact]
    public void AlternativeEquipmentSupportsDirectTotalOperatingRateAndApproximationLabels()
    {
        SimulationConfiguration approximate = Copy(HelpDesk(), model: QueueingModelType.MGC,
            arrival: Exponential(8), service: new DistributionConfiguration
            {
                DistributionType = DistributionType.Gamma,
                Mean = .1,
                Variance = .0025
            }, servers: 2);
        QueueCostAlternative[] alternatives =
        [
            new("Two standard servers", Copy(HelpDesk(), servers: 2), 999, TotalOperatingCostPerTimeUnit: 500),
            new("Two gamma-service stations", approximate, 0, TotalOperatingCostPerTimeUnit: 700)
        ];

        IReadOnlyList<QueueCostAlternativeResult> results = _costs.CompareAlternatives(alternatives, HelpDeskCosts());

        Assert.Equal(2, results.Count);
        Assert.Equal(500, results[0].OperatingCostRate);
        AssertValue(500 + 1000 * 16d / 105, results[0].TotalCostRate, 10);
        Assert.Equal(AnalysisValueStatus.Approximate, results[1].Classification);
        Assert.NotNull(results[1].TotalCostRate);
        Assert.Contains(results[1].Warnings, warning => warning.Contains("approximation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CostAnalysisServiceIsRegisteredWithEngineServices()
    {
        var services = new ServiceCollection().AddQueueSimulatorEngine();
        ServiceDescriptor descriptor = Assert.Single(services,
            item => item.ServiceType == typeof(IQueueingCostAnalysisService));
        Assert.Equal(typeof(QueueingCostAnalysisService), descriptor.ImplementationType);
    }

    private static SimulationConfiguration HelpDesk() => new()
    {
        ModelType = QueueingModelType.MMC,
        ServerCount = 2,
        TimeUnitLabel = "Hours",
        MaxSimulationTime = 10,
        ArrivalDistribution = Exponential(8),
        ServiceDistribution = Exponential(10)
    };

    private static void AssertValue(double expected, double? actual, int precision)
    {
        Assert.True(actual.HasValue, "Expected an available finite analytical value.");
        Assert.Equal(expected, actual.Value, precision);
    }

    private static QueueCostParameters HelpDeskCosts() => new(
        QueueCostMode.QueueWaiting, 250, 1000, 0, "CU", "Hours");

    private static DistributionConfiguration Exponential(double rate) => new()
    {
        DistributionType = DistributionType.Exponential,
        Rate = rate
    };

    private static SimulationConfiguration Copy(SimulationConfiguration source,
        QueueingModelType? model = null, DistributionConfiguration? arrival = null,
        DistributionConfiguration? service = null, int? servers = null) => new()
    {
        ModelType = model ?? source.ModelType,
        ServerCount = servers ?? source.ServerCount,
        Discipline = source.Discipline,
        TimeUnitLabel = source.TimeUnitLabel,
        PriorityProbabilities = source.PriorityProbabilities,
        RandomSeed = source.RandomSeed,
        MaxSimulationTime = source.MaxSimulationTime,
        MaxCustomers = source.MaxCustomers,
        FirstArrivalAtTimeZero = source.FirstArrivalAtTimeZero,
        ArrivalDistribution = arrival ?? source.ArrivalDistribution,
        ServiceDistribution = service ?? source.ServiceDistribution
    };
}
