using Microsoft.Extensions.DependencyInjection;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.DependencyInjection;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Tests;

public sealed class QueueingAnalysisTests
{
    private readonly QueueingAnalysisService _analysis = new();

    [Fact]
    public void CaseA_Mm1ExactReferenceAndSystemSizeProbability()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.MM1, 1,
            Exponential(.1), Exponential(.125)));

        Assert.Equal(.8, V(result.TrafficIntensity), 12);
        Assert.Equal(.2, V(result.ProbabilitySystemEmpty), 12);
        Assert.Equal(.8, V(result.ProbabilityOfWaiting), 12);
        Assert.Equal(32, V(result.MeanWaitingTime), 10);
        Assert.Equal(40, V(result.MeanTurnaroundTime), 10);
        Assert.Equal(3.2, V(result.MeanQueueLength), 10);
        Assert.Equal(4, V(result.MeanNumberInSystem), 10);
        Assert.Equal(.8, V(result.ExpectedBusyServers), 12);
        Assert.Equal(.1024, V(result.ProbabilityOfSystemSize(3)), 12);
        Assert.Contains("exactly n customers in the system", result.ProbabilityOfSystemSize(3).Note);
        Assert.Equal(AnalysisValueStatus.Exact, result.MeanWaitingTime.Status);
        Assert.Equal(QueueStabilityStatus.Stable, result.Stability);
        Assert.Equal(1.0 / 10, V(result.ArrivalRate), 12);
        Assert.Equal(1.0 / 8, V(result.ServiceRatePerServer), 12);
        Assert.Equal(1.0 / 8, V(result.TotalServiceCapacity), 12);
    }

    [Fact]
    public void CaseB_Mg1PollaczekKhinchineReference()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.MG1, 1,
            Exponential(.1), Uniform(7, 9)));

        Assert.Equal(8, V(result.MeanServiceTime), 12);
        Assert.Equal(1.0 / 3, V(result.ServiceVariance), 12);
        Assert.Equal(.8, V(result.TrafficIntensity), 12);
        Assert.Equal(16.0833333333333, V(result.MeanWaitingTime), 10);
        Assert.Equal(24.0833333333333, V(result.MeanTurnaroundTime), 10);
        Assert.Equal(1.60833333333333, V(result.MeanQueueLength), 10);
        Assert.Equal(2.40833333333333, V(result.MeanNumberInSystem), 10);
        Assert.Equal(.8, V(result.ProbabilityOfWaiting), 12);
        Assert.Equal(AnalysisValueStatus.Exact, result.MeanWaitingTime.Status);
    }

    [Fact]
    public void DiscretePoissonArrivalsAreAnalyzedAsGeneralRatherThanExponential()
    {
        var config = new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.FirstComeFirstServed,
            MaxCustomers = 10,
            ArrivalDistribution = new()
            {
                DistributionType = DistributionType.Poisson,
                PoissonLambda = 1.8,
                PoissonTimeStep = .5
            },
            ServiceDistribution = new() { DistributionType = DistributionType.Deterministic, Mean = .25 }
        };

        QueueingAnalysisResult result = _analysis.Analyze(config);

        Assert.Equal("Marchal G/G/1 approximation", result.MethodName);
        Assert.Equal(.9, V(result.MeanInterarrivalTime), 12);
        Assert.Equal(.45, V(result.ArrivalVariance), 12);
        Assert.Equal(1 / .9, V(result.ArrivalRate), 12);
        Assert.Equal(.45 / (.9 * .9), V(result.ArrivalSquaredCoefficientOfVariation), 12);
        Assert.Equal(AnalysisValueStatus.Approximate, result.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilityOfWaiting.Status);
    }

    [Fact]
    public void PoissonPriorityConfigurationDoesNotReceiveExactMM1PriorityFormulas()
    {
        var config = new SimulationConfiguration
        {
            ModelType = QueueingModelType.GG1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            PriorityProbabilities = new Dictionary<int, double> { [1] = .5, [2] = .5 },
            MaxCustomers = 10,
            ArrivalDistribution = new() { DistributionType = DistributionType.Poisson, PoissonLambda = 1.8 },
            ServiceDistribution = new() { DistributionType = DistributionType.Exponential, Rate = 2 }
        };

        QueueingAnalysisResult result = _analysis.Analyze(config);

        Assert.Contains("priority theory unavailable", result.MethodName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.MeanWaitingTime.Status);
        Assert.NotEqual(AnalysisValueStatus.Exact, result.PriorityClassAnalysisStatus);
        Assert.Equal(AnalysisValueStatus.Exact, result.ProbabilitySystemEmpty.Status);
    }

    [Fact]
    public void CaseC_Mmc3ErlangCReference()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.MMC, 3,
            Exponential(12), Exponential(6)));

        Assert.Equal(2.0 / 3, V(result.TrafficIntensity), 12);
        Assert.Equal(1.0 / 9, V(result.ProbabilitySystemEmpty), 12);
        Assert.Equal(4.0 / 9, V(result.ProbabilityOfWaiting), 12);
        Assert.Equal(2.0 / 27, V(result.MeanWaitingTime), 12);
        Assert.Equal(13.0 / 54, V(result.MeanTurnaroundTime), 12);
        Assert.Equal(8.0 / 9, V(result.MeanQueueLength), 12);
        Assert.Equal(26.0 / 9, V(result.MeanNumberInSystem), 12);
        Assert.Equal(2, V(result.ExpectedBusyServers), 12);
    }

    [Fact]
    public void CaseD_Mgc2UsesServiceVariabilityAdjustmentAndDoesNotExposeBaselineProbabilitiesAsExact()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.MGC, 2,
            Exponential(.1), Uniform(10, 20)));

        Assert.Equal(.75, V(result.TrafficIntensity), 12);
        Assert.Equal(15, V(result.MeanServiceTime), 12);
        Assert.Equal(1.0 / 27, V(result.ServiceSquaredCoefficientOfVariation), 12);
        QueueingAnalysisResult baseline = _analysis.Analyze(Config(QueueingModelType.MMC, 2,
            Exponential(.1), Exponential(1.0 / 15)));
        Assert.Equal(135.0 / 7, V(baseline.MeanWaitingTime), 10); // Independent M/M/2 baseline reference.
        Assert.Equal(10, V(result.MeanWaitingTime), 10);
        Assert.Equal(25, V(result.MeanTurnaroundTime), 10);
        Assert.Equal(1, V(result.MeanQueueLength), 10);
        Assert.Equal(2.5, V(result.MeanNumberInSystem), 10);
        Assert.Equal(AnalysisValueStatus.Approximate, result.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilitySystemEmpty.Status);
        Assert.Null(result.ProbabilitySystemEmpty.Value);
        Assert.Null(result.ProbabilityOfWaiting.Value);
        Assert.Contains(result.AssumptionsAndLimitations, x => x.Contains("baseline P0 and Pw are not M/G/C probabilities"));
    }

    [Fact]
    public void CaseE_Ggc3MatchesIndependentVariabilityAdjustedReference()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.GGC, 3,
            Gamma(7.5, 40), Uniform(10, 20)));
        double expectedCa2 = 40 / (7.5 * 7.5);
        double expectedCs2 = (100.0 / 12) / (15 * 15);
        double expectedWait = (20.0 / 3) * (expectedCa2 + expectedCs2) / 2;
        double expectedLq = expectedWait / 7.5;

        Assert.Equal(2.0 / 3, V(result.TrafficIntensity), 12);
        Assert.Equal(32.0 / 45, V(result.ArrivalSquaredCoefficientOfVariation), 12);
        Assert.Equal(1.0 / 27, V(result.ServiceSquaredCoefficientOfVariation), 12);
        QueueingAnalysisResult baseline = _analysis.Analyze(Config(QueueingModelType.MMC, 3,
            Exponential(1 / 7.5), Exponential(1.0 / 15)));
        Assert.Equal(20.0 / 3, V(baseline.MeanWaitingTime), 10); // Independent M/M/3 baseline reference.
        Assert.Equal(202.0 / 81, V(result.MeanWaitingTime), 10);
        Assert.Equal(expectedWait, V(result.MeanWaitingTime), 10);
        Assert.Equal(17.4938271604938, V(result.MeanTurnaroundTime), 10);
        Assert.Equal(expectedLq, V(result.MeanQueueLength), 10);
        Assert.Equal(2.33251028806584, V(result.MeanNumberInSystem), 10);
        Assert.Equal(AnalysisValueStatus.Approximate, result.MeanQueueLength.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilityOfWaiting.Status);
    }

    [Fact]
    public void CaseF_Gg1UsesEffectivePositiveTruncatedNormalMoments()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.GG1, 1,
            Gamma(10, 20), new() { DistributionType = DistributionType.Normal, Mean = 8, StandardDeviation = 5 }));
        double meanS = V(result.MeanServiceTime);
        double varS = V(result.ServiceVariance);
        double rho = meanS / 10;
        double ca2 = 20.0 / 100;
        double cs2 = varS / (meanS * meanS);
        double expectedLq = rho * rho * (1 + cs2) * (ca2 + rho * rho * cs2) /
            (2 * (1 - rho) * (1 + rho * rho * cs2));
        double expectedWq = expectedLq * 10;

        Assert.Equal(8.58676, meanS, 4);
        Assert.Equal(19.96, varS, 1);
        Assert.Equal(AnalysisValueStatus.Approximate, result.MeanServiceTime.Status);
        Assert.Equal(AnalysisValueStatus.Approximate, result.ServiceVariance.Status);
        Assert.Equal(expectedLq, V(result.MeanQueueLength), 11);
        Assert.Equal(expectedWq, V(result.MeanWaitingTime), 11);
        Assert.Equal(meanS + expectedWq, V(result.MeanTurnaroundTime), 11);
        Assert.Equal(AnalysisValueStatus.Approximate, result.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilityOfWaiting.Status);
        Assert.NotEqual(AnalysisValueStatus.Exact, result.MeanWaitingTime.Status);
    }

    [Fact]
    public void CaseG_PriorityClassTheoryAndWeightedMeansMatchAggregateMm1()
    {
        SimulationConfiguration config = Config(QueueingModelType.MM1, 1,
            Exponential(.1), Exponential(.125), SchedulingDiscipline.PreemptivePriority);
        config = new SimulationConfiguration
        {
            ModelType = config.ModelType,
            ServerCount = config.ServerCount,
            Discipline = config.Discipline,
            MaxCustomers = config.MaxCustomers,
            MaxSimulationTime = config.MaxSimulationTime,
            ArrivalDistribution = config.ArrivalDistribution,
            ServiceDistribution = config.ServiceDistribution,
            PriorityProbabilities = new Dictionary<int, double> { [1] = 1.0 / 3, [2] = 1.0 / 3, [3] = 1.0 / 3 }
        };
        QueueingAnalysisResult result = _analysis.Analyze(config);
        PriorityClassAnalysisResult[] classes = result.PriorityClasses.ToArray();

        Assert.Equal(120.0 / 11, V(classes[0].MeanTurnaroundTime), 10);
        Assert.Equal(1800.0 / 77, V(classes[1].MeanTurnaroundTime), 10);
        Assert.Equal(600.0 / 7, V(classes[2].MeanTurnaroundTime), 10);
        for (int i = 0; i < classes.Length; i++)
            Assert.Equal(V(classes[i].MeanTurnaroundTime) - 8, V(classes[i].MeanTotalWaitingTime), 10);
        Assert.Equal(40, classes.Sum(c => c.ArrivalProbability * V(c.MeanTurnaroundTime)), 10);
        Assert.Equal(32, classes.Sum(c => c.ArrivalProbability * V(c.MeanTotalWaitingTime)), 10);
        Assert.Equal(4, classes.Sum(c => V(c.MeanNumberInSystem)), 10);
        Assert.Equal(3.2, classes.Sum(c => V(c.MeanNumberWaiting)), 10);
        Assert.Equal(40, V(result.MeanTurnaroundTime), 10);
        Assert.Equal(32, V(result.MeanWaitingTime), 10);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilityOfWaiting.Status);
        Assert.Equal(AnalysisValueStatus.Exact, result.PriorityClassAnalysisStatus);
        Assert.Equal(AnalysisValueStatus.Exact, classes[0].MeanTurnaroundTime.Status);
    }

    [Fact]
    public void MultiServerPriorityAnalysisDoesNotPresentFcfsApproximationAsPriorityTheory()
    {
        SimulationConfiguration config = Config(QueueingModelType.MGC, 3,
            Exponential(.2), Gamma(3, 2), SchedulingDiscipline.PreemptivePriority);

        QueueingAnalysisResult result = _analysis.Analyze(config);

        Assert.Equal(QueueStabilityStatus.Stable, result.Stability);
        Assert.Equal(AnalysisValueStatus.Exact, result.TrafficIntensity.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilitySystemEmpty.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilityOfWaiting.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.MeanTurnaroundTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.MeanQueueLength.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.MeanNumberInSystem.Status);
        Assert.Empty(result.PriorityClasses);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.PriorityClassAnalysisStatus);
        Assert.Contains(result.AssumptionsAndLimitations, note => note.Contains("simulation-only for waiting", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ZeroProbabilityClassesAreRetainedButExcludedFromWeightedPriorityAverages()
    {
        SimulationConfiguration config = new()
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            MaxCustomers = 100,
            MaxSimulationTime = null,
            ArrivalDistribution = Exponential(.1),
            ServiceDistribution = Exponential(.125),
            PriorityProbabilities = new Dictionary<int, double> { [1] = 0, [2] = .4, [3] = .6 }
        };
        QueueingAnalysisResult result = _analysis.Analyze(config);
        PriorityClassAnalysisResult zero = result.PriorityClasses.Single(c => c.Priority == 1);

        Assert.Equal(0, zero.ArrivalProbability);
        Assert.Equal(0, V(zero.ArrivalRate), 12);
        Assert.Equal(40, result.PriorityClasses.Sum(c => c.ArrivalProbability * V(c.MeanTurnaroundTime)), 10);
        Assert.Equal(32, result.PriorityClasses.Sum(c => c.ArrivalProbability * V(c.MeanTotalWaitingTime)), 10);
    }

    [Fact]
    public void ManualPriorityDatasetHasNoStochasticPriorityClassTheory()
    {
        SimulationConfiguration config = new()
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            Discipline = SchedulingDiscipline.PreemptivePriority,
            MaxCustomers = null,
            MaxSimulationTime = null,
            ArrivalDistribution = Exponential(.1),
            ServiceDistribution = Exponential(.125),
            ManualCustomers = new ManualCustomerDataset([new(1, 0, 2, 1)])
        };
        QueueingAnalysisResult result = _analysis.Analyze(config);

        Assert.Empty(result.PriorityClasses);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.PriorityClassAnalysisStatus);
        Assert.Contains(result.AssumptionsAndLimitations, x => x.Contains("unavailable for a finite manual customer dataset"));
        Assert.Equal(QueueStabilityStatus.Unavailable, result.Stability);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilitySystemEmpty.Status);
    }

    [Theory]
    [InlineData(QueueingModelType.MM1, QueueingModelType.MMC)]
    [InlineData(QueueingModelType.MG1, QueueingModelType.MGC)]
    [InlineData(QueueingModelType.GG1, QueueingModelType.GGC)]
    public void MultiServerFormulaReducesToSingleServerWhenCEqualsOne(QueueingModelType single, QueueingModelType multi)
    {
        DistributionConfiguration arrival = single == QueueingModelType.GG1 ? Gamma(9, 18) : Exponential(1.0 / 9);
        DistributionConfiguration service = single == QueueingModelType.MM1 ? Exponential(1.0 / 6) : Uniform(4, 8);
        QueueingAnalysisResult one = _analysis.Analyze(Config(single, 1, arrival, service));
        QueueingAnalysisResult many = _analysis.Analyze(Config(multi, 1, arrival, service));

        Assert.Equal(V(one.MeanWaitingTime), V(many.MeanWaitingTime), 10);
        Assert.Equal(V(one.MeanTurnaroundTime), V(many.MeanTurnaroundTime), 10);
        Assert.Equal(V(one.MeanQueueLength), V(many.MeanQueueLength), 10);
        Assert.Equal(V(one.MeanNumberInSystem), V(many.MeanNumberInSystem), 10);
        Assert.Equal(one.MeanWaitingTime.Status, many.MeanWaitingTime.Status);
    }

    [Fact]
    public void ExponentialSpecialCasesReduceToExactMmFormulas()
    {
        QueueingAnalysisResult mm1 = _analysis.Analyze(Config(QueueingModelType.MM1, 1, Exponential(.2), Exponential(.25)));
        QueueingAnalysisResult mmcOne = _analysis.Analyze(Config(QueueingModelType.MMC, 1, Exponential(.2), Exponential(.25)));
        QueueingAnalysisResult gg1 = _analysis.Analyze(Config(QueueingModelType.GG1, 1, Exponential(.2), Exponential(.25)));
        QueueingAnalysisResult mmc = _analysis.Analyze(Config(QueueingModelType.MMC, 4, Exponential(3), Exponential(1)));
        QueueingAnalysisResult mgc = _analysis.Analyze(Config(QueueingModelType.MGC, 4, Exponential(3), Exponential(1)));
        QueueingAnalysisResult ggc = _analysis.Analyze(Config(QueueingModelType.GGC, 4, Exponential(3), Exponential(1)));
        QueueingAnalysisResult mg1 = _analysis.Analyze(Config(QueueingModelType.MG1, 1, Exponential(.1), Uniform(7, 9)));
        QueueingAnalysisResult gg1Poisson = _analysis.Analyze(Config(QueueingModelType.GG1, 1, Exponential(.1), Uniform(7, 9)));

        Assert.Equal(V(mm1.MeanWaitingTime), V(gg1.MeanWaitingTime), 12);
        Assert.True(mmcOne.HasGeometricStationarySystemSize);
        Assert.Equal(V(mm1.ProbabilityOfSystemSize(4)), V(mmcOne.ProbabilityOfSystemSize(4)), 12);
        Assert.Equal(AnalysisValueStatus.Exact, gg1.MeanWaitingTime.Status);
        Assert.Equal(V(mmc.MeanWaitingTime), V(mgc.MeanWaitingTime), 12);
        Assert.Equal(V(mmc.MeanWaitingTime), V(ggc.MeanWaitingTime), 12);
        Assert.Equal(V(mg1.MeanWaitingTime), V(gg1Poisson.MeanWaitingTime), 12);
        Assert.Equal(V(mg1.MeanQueueLength), V(gg1Poisson.MeanQueueLength), 12);
        Assert.Equal(AnalysisValueStatus.Exact, mgc.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Exact, ggc.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Exact, gg1Poisson.MeanWaitingTime.Status);
    }

    [Fact]
    public void UnitScvFromNonExponentialInputsDoesNotPromoteMultiServerApproximationToExactTheory()
    {
        double[] unitScvObservations = [1, 1, 4 + 3 * Math.Sqrt(2)];
        var empirical = new DistributionConfiguration
        {
            DistributionType = DistributionType.Empirical,
            Observations = unitScvObservations
        };

        QueueingAnalysisResult mgc = _analysis.Analyze(Config(QueueingModelType.MGC, 2,
            Exponential(.1), empirical));
        QueueingAnalysisResult ggc = _analysis.Analyze(Config(QueueingModelType.GGC, 2,
            empirical, empirical));

        Assert.Equal(1, V(mgc.ServiceSquaredCoefficientOfVariation), 10);
        Assert.Equal(AnalysisValueStatus.Approximate, mgc.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, mgc.ProbabilitySystemEmpty.Status);
        Assert.Equal(1, V(ggc.ArrivalSquaredCoefficientOfVariation), 10);
        Assert.Equal(1, V(ggc.ServiceSquaredCoefficientOfVariation), 10);
        Assert.Equal(AnalysisValueStatus.Approximate, ggc.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, ggc.ProbabilityOfWaiting.Status);
    }

    [Fact]
    public void DeterministicSingleServerNoWaitIsExact()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.GG1, 1,
            Deterministic(10), Deterministic(8)));

        Assert.Equal(0, V(result.MeanWaitingTime), 12);
        Assert.Equal(0, V(result.MeanQueueLength), 12);
        Assert.Equal(.2, V(result.ProbabilitySystemEmpty), 12);
        Assert.Equal(0, V(result.ProbabilityOfWaiting), 12);
        Assert.Equal(AnalysisValueStatus.Exact, result.MeanWaitingTime.Status);
    }

    [Theory]
    [InlineData(1.0, QueueStabilityStatus.Critical)]
    [InlineData(1.25, QueueStabilityStatus.Overloaded)]
    public void CriticalAndOverloadedSystemsHaveNoFiniteSteadyStateMetrics(double offeredLoad, QueueStabilityStatus expected)
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.MM1, 1,
            Exponential(1), Exponential(1 / offeredLoad)));

        Assert.Equal(expected, result.Stability);
        Assert.Equal(offeredLoad, V(result.TrafficIntensity), 12);
        Assert.Equal(AnalysisValueStatus.NoFiniteSteadyState, result.MeanWaitingTime.Status);
        Assert.Null(result.MeanWaitingTime.Value);
        Assert.Equal(AnalysisValueStatus.NoFiniteSteadyState, result.ProbabilitySystemEmpty.Status);
        Assert.Null(result.ProbabilityOfWaiting.Value);
        Assert.True(double.IsFinite(V(result.ArrivalRate)));
        Assert.True(double.IsFinite(V(result.ServiceRatePerServer)));
    }

    [Fact]
    public void NearCriticalAndLargeServerCountRemainNumericallyFiniteOrExplicitlyUnavailable()
    {
        QueueingAnalysisResult near = _analysis.Analyze(Config(QueueingModelType.MM1, 1,
            Exponential(1), Exponential(1.000000001)));
        Assert.Equal(QueueStabilityStatus.Stable, near.Stability);
        Assert.True(double.IsFinite(V(near.MeanWaitingTime)));
        Assert.True(V(near.MeanWaitingTime) > 1e8);

        QueueingAnalysisResult large = _analysis.Analyze(Config(QueueingModelType.MMC, 100,
            Exponential(1), Exponential(1)));
        Assert.Equal(QueueStabilityStatus.Stable, large.Stability);
        Assert.All(new[] { large.TrafficIntensity, large.MeanWaitingTime, large.MeanTurnaroundTime,
            large.MeanQueueLength, large.MeanNumberInSystem }, metric =>
        {
            if (metric.Value.HasValue) Assert.True(double.IsFinite(metric.Value.Value));
        });
        Assert.InRange(V(large.MeanWaitingTime), 0, 1e-10);
    }

    [Fact]
    public void AnalysisDoesNotRequireAnySimulationTerminationCondition()
    {
        SimulationConfiguration configuration = new()
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            MaxCustomers = null,
            MaxSimulationTime = null,
            ArrivalDistribution = Exponential(.1),
            ServiceDistribution = Exponential(.125)
        };
        Assert.Equal(32, V(_analysis.Analyze(configuration).MeanWaitingTime), 10);
    }

    [Fact]
    public void ValidExtremeDurationsNeverLeakInfiniteRateValues()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.GG1, 1,
            Deterministic(1e-320), Deterministic(5e-321)));

        Assert.Equal(QueueStabilityStatus.Stable, result.Stability);
        Assert.Equal(.5, V(result.TrafficIntensity), 12);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ArrivalRate.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ServiceRatePerServer.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.TotalServiceCapacity.Status);
        Assert.All(AllMetrics(result), metric =>
        {
            if (metric.Value.HasValue) Assert.True(double.IsFinite(metric.Value.Value));
        });
    }

    [Fact]
    public void ErlangCUsesLogDomainForTenThousandServersAndMarksUnderflowUnavailable()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.MMC, 10_000,
            Exponential(5_000), Exponential(1)));

        Assert.Equal(QueueStabilityStatus.Stable, result.Stability);
        Assert.Equal(.5, V(result.TrafficIntensity), 12);
        foreach (QueueingAnalysisMetric metric in new[] { result.ProbabilitySystemEmpty, result.ProbabilityOfWaiting,
                     result.MeanWaitingTime, result.MeanQueueLength, result.MeanNumberInSystem })
        {
            if (metric.Value.HasValue) Assert.True(double.IsFinite(metric.Value.Value));
            else Assert.Equal(AnalysisValueStatus.Unavailable, metric.Status);
        }
    }

    [Fact]
    public void ManualDatasetDoesNotReceiveTheoryFromUnusedDistributions()
    {
        SimulationConfiguration invalidMm1 = new()
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            ManualCustomers = new ManualCustomerDataset([new(1, 0, 1)]),
            MaxCustomers = null,
            MaxSimulationTime = null,
            ArrivalDistribution = Deterministic(2),
            ServiceDistribution = Deterministic(1)
        };
        QueueingAnalysisResult manual = _analysis.Analyze(invalidMm1);
        Assert.Equal(QueueStabilityStatus.Unavailable, manual.Stability);
        Assert.Equal(AnalysisValueStatus.Unavailable, manual.MeanWaitingTime.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, manual.ArrivalRate.Status);
        Assert.Contains(manual.AssumptionsAndLimitations, note => note.Contains("finite manual customer dataset"));
        Assert.Throws<NotSupportedException>(() => _analysis.Analyze(Config(QueueingModelType.MG1, 1,
            Exponential(.1), Uniform(1, 2), SchedulingDiscipline.NonPreemptivePriority)));
    }

    [Fact]
    public void AnalysisUsesEffectiveMomentsAndDoesNotMutateConfiguration()
    {
        SimulationConfiguration config = Config(QueueingModelType.GG1, 1,
            Gamma(10, 20), new() { DistributionType = DistributionType.Normal, Mean = 8, StandardDeviation = 5 });
        object originalArrival = config.ArrivalDistribution;
        object originalService = config.ServiceDistribution;
        QueueingAnalysisResult result = _analysis.Analyze(config);

        Assert.Same(originalArrival, config.ArrivalDistribution);
        Assert.Same(originalService, config.ServiceDistribution);
        Assert.Equal(8.58676, V(result.MeanServiceTime), 4);
        Assert.Equal(19.96, V(result.ServiceVariance), 1);
        Assert.Equal(.2, V(result.ArrivalSquaredCoefficientOfVariation), 12);
    }

    [Fact]
    public void ComparisonPairsCompatibleMetricsAndDefinesZeroReferencePercentageAsUnavailable()
    {
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        SimulationConfiguration simulationConfig = new()
        {
            ModelType = QueueingModelType.GG1,
            ServerCount = 1,
            ArrivalDistribution = Deterministic(10),
            ServiceDistribution = Deterministic(8),
            MaxCustomers = 3,
            MaxSimulationTime = null,
            FirstArrivalAtTimeZero = true
        };
        engine.Initialize(simulationConfig);
        SimulationStatistics simulated = engine.RunToCompletion();
        QueueingAnalysisResult theory = _analysis.Analyze(simulationConfig);
        SimulationTheoryComparison comparison = _analysis.Compare(simulated, theory);
        AnalysisMetricComparison waiting = comparison.Metrics.Single(m => m.MetricName == "Mean total waiting time");

        Assert.Equal(0, waiting.ActualValue!.Value, 12);
        Assert.Equal(0, waiting.ReferenceValue!.Value, 12);
        Assert.Equal(0, waiting.AbsoluteDifference!.Value, 12);
        Assert.Null(waiting.AbsolutePercentageError);
        Assert.Contains("undefined for a zero reference", waiting.Limitation);
        Assert.DoesNotContain(comparison.Metrics, m => m.MetricName.Contains("response time", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(comparison.Metrics, m => m.MetricName == "Mean busy servers");
    }

    [Fact]
    public void ComparisonDoesNotTreatPriorityTurnaroundAsResponseTime()
    {
        QueueingAnalysisResult theory = _analysis.Analyze(Config(QueueingModelType.MM1, 1,
            Exponential(.1), Exponential(.125), SchedulingDiscipline.PreemptivePriority));
        var stats = new SimulationStatistics
        {
            TotalArrivals = 1,
            CompletedCustomers = 1,
            TotalSimulationTime = 10,
            AverageResponseTime = 1,
            AverageTurnaroundTime = 40,
            AverageWaitingTime = 32
        };
        SimulationTheoryComparison comparison = _analysis.Compare(stats, theory);
        Assert.Equal(40, comparison.Metrics.Single(m => m.MetricName == "Mean turnaround time").ReferenceValue!.Value, 10);
        Assert.DoesNotContain(comparison.Metrics, m => m.MetricName.Contains("response", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void StableMm1PriorityProvidesExactEmptyProbabilityButNoUnsupportedWaitProbability()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.MM1, 1,
            Exponential(.1), Exponential(.125), SchedulingDiscipline.PreemptivePriority));

        Assert.Equal(.2, V(result.ProbabilitySystemEmpty), 12);
        Assert.Equal(AnalysisValueStatus.Exact, result.ProbabilitySystemEmpty.Status);
        Assert.Null(result.ProbabilityOfWaiting.Value);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilityOfWaiting.Status);
    }

    [Fact]
    public void StableNonMarkovSingleServerPriorityProvidesOnlyExactEmptyProbability()
    {
        QueueingAnalysisResult result = _analysis.Analyze(Config(QueueingModelType.GG1, 1,
            Uniform(8, 12), Uniform(6, 10), SchedulingDiscipline.PreemptivePriority));

        Assert.Equal(.8, V(result.TrafficIntensity), 12);
        Assert.Equal(.2, V(result.ProbabilitySystemEmpty), 12);
        Assert.Equal(AnalysisValueStatus.Exact, result.ProbabilitySystemEmpty.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.ProbabilityOfWaiting.Status);
        Assert.Equal(AnalysisValueStatus.Unavailable, result.MeanWaitingTime.Status);
    }

    [Fact]
    public void ComparisonMarksPercentageOverflowUnavailableWithoutReplacingActualData()
    {
        QueueingAnalysisResult theory = _analysis.Analyze(Config(QueueingModelType.MM1, 1,
            Exponential(5e307), Exponential(1e308)));
        var simulation = new SimulationStatistics
        {
            CompletedCustomers = 1,
            TotalArrivals = 1,
            AverageWaitingTime = double.MaxValue,
            TotalSimulationTime = 1
        };

        AnalysisMetricComparison waiting = _analysis.Compare(simulation, theory).Metrics
            .Single(row => row.MetricName == "Mean total waiting time");
        Assert.Equal(double.MaxValue, waiting.ActualValue);
        Assert.Null(waiting.AbsolutePercentageError);
        Assert.Contains("finite floating-point range", waiting.Limitation);
    }

    [Fact]
    public void AnalysisServiceIsRegisteredThroughEngineDependencyInjection()
    {
        IServiceCollection services = new DescriptorCollection();
        services.AddQueueSimulatorEngine();
        ServiceDescriptor descriptor = Assert.Single(services, item => item.ServiceType == typeof(IQueueingAnalysisService));
        Assert.Equal(typeof(QueueingAnalysisService), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        ServiceDescriptor visualizationDescriptor = Assert.Single(services,
            item => item.ServiceType == typeof(ISimulationVisualizationDataService));
        Assert.Equal(typeof(SimulationVisualizationDataService), visualizationDescriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, visualizationDescriptor.Lifetime);
    }

    private static SimulationConfiguration Config(QueueingModelType model, int servers,
        DistributionConfiguration arrival, DistributionConfiguration service,
        SchedulingDiscipline discipline = SchedulingDiscipline.FirstComeFirstServed) => new()
    {
        ModelType = model,
        ServerCount = servers,
        Discipline = discipline,
        MaxCustomers = 100,
        MaxSimulationTime = null,
        ArrivalDistribution = arrival,
        ServiceDistribution = service
    };

    private static DistributionConfiguration Exponential(double rate) => new() { DistributionType = DistributionType.Exponential, Rate = rate };
    private static DistributionConfiguration Uniform(double min, double max) => new() { DistributionType = DistributionType.Uniform, Minimum = min, Maximum = max };
    private static DistributionConfiguration Deterministic(double mean) => new() { DistributionType = DistributionType.Deterministic, Mean = mean };
    private static DistributionConfiguration Gamma(double mean, double variance) => new() { DistributionType = DistributionType.Gamma, Mean = mean, Variance = variance };
    private static double V(QueueingAnalysisMetric metric) => metric.Value ?? throw new Xunit.Sdk.XunitException($"Expected finite value, found {metric.Status}: {metric.Note}");

    private static IEnumerable<QueueingAnalysisMetric> AllMetrics(QueueingAnalysisResult result) =>
    [
        result.ArrivalRate, result.ServiceRatePerServer, result.TotalServiceCapacity, result.MeanInterarrivalTime,
        result.MeanServiceTime, result.ArrivalVariance, result.ServiceVariance,
        result.ArrivalSquaredCoefficientOfVariation, result.ServiceSquaredCoefficientOfVariation,
        result.TrafficIntensity, result.ProbabilitySystemEmpty, result.ProbabilityOfWaiting,
        result.MeanWaitingTime, result.MeanTurnaroundTime, result.MeanQueueLength,
        result.MeanNumberInSystem, result.ExpectedBusyServers
    ];

    private sealed class DescriptorCollection : List<ServiceDescriptor>, IServiceCollection
    {
    }
}
