using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.DependencyInjection;
using QueueSimulator.Engine.Random;
using Microsoft.Extensions.DependencyInjection;

namespace QueueSimulator.Tests;

public sealed class GoodnessOfFitTests
{
    private readonly DistributionCdfService _cdf = new();
    private readonly GoodnessOfFitService _service;

    public GoodnessOfFitTests() => _service = new GoodnessOfFitService(_cdf);

    [Fact]
    public void ReferenceA_EqualProbabilityCategoriesMatchesPearsonAndChiSquareTailReference()
    {
        double[] probability = [.2, .2, .2, .2, .2];
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Categorical,
            CategoryProbabilities: probability);
        long[] observed = [18, 22, 20, 16, 24];
        GoodnessOfFitBinSpec[] specs = probability.Select((p, i) => new GoodnessOfFitBinSpec(
            $"Category {i + 1}", i, i + 1, i, SuppliedProbability: p)).ToArray();
        GoodnessOfFitTestResult result = _service.Test(FrequencyRequest(d, observed, specs));

        Assert.Equal(100, result.SampleSize);
        Assert.Equal([20d, 20, 20, 20, 20], result.Bins.Select(row => row.ExpectedFrequency));
        Assert.Equal(2, result.ChiSquareStatistic, 12);
        Assert.Equal(4, result.DegreesOfFreedom);
        Assert.NotNull(result.CriticalValue);
        Assert.NotNull(result.PValue);
        Assert.Equal(9.487729036781154, result.CriticalValue.Value, 9);
        Assert.Equal(0.7357588823428847, result.PValue.Value, 12);
        Assert.False(result.RejectNullHypothesis);
        Assert.Equal("Fail to reject the null hypothesis.", result.Decision);
        Assert.Equal(GoodnessOfFitValidity.Valid, result.Validity);
    }

    [Fact]
    public void IdenticalObservedAndExpectedFrequenciesGiveZeroStatisticAndUnitPValue()
    {
        double[] probabilities = [.2, .2, .2, .2, .2];
        GoodnessOfFitDistribution distribution = new(GoodnessOfFitDistributionType.Categorical,
            CategoryProbabilities: probabilities);
        GoodnessOfFitBinSpec[] bins = probabilities.Select((p, i) => new GoodnessOfFitBinSpec(
            $"Category {i + 1}", i, i + 1, i, SuppliedProbability: p)).ToArray();

        GoodnessOfFitTestResult result = _service.Test(FrequencyRequest(distribution, [20, 20, 20, 20, 20], bins));

        Assert.Equal(0, result.ChiSquareStatistic, 12);
        Assert.Equal(1, result.PValue);
        Assert.False(result.RejectNullHypothesis);
        Assert.Equal("Fail to reject the null hypothesis.", result.Decision);
    }

    [Fact]
    public void ReferenceB_StronglyIncompatibleSampleRejectsNull()
    {
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Categorical,
            CategoryProbabilities: [.2, .2, .2, .2, .2]);
        long[] observed = [100, 0, 0, 0, 0];
        GoodnessOfFitBinSpec[] specs = Enumerable.Range(0, 5).Select(i =>
            new GoodnessOfFitBinSpec($"Category {i}", i, i + 1, i, SuppliedProbability: .2)).ToArray();
        GoodnessOfFitTestResult result = _service.Test(FrequencyRequest(d, observed, specs));
        Assert.Equal(400, result.ChiSquareStatistic, 12);
        Assert.True(result.RejectNullHypothesis);
        Assert.Equal("Reject the null hypothesis.", result.Decision);
    }

    [Fact]
    public void ReferenceC_PoissonFixedMeanTwoAccountsForFivePlusTailExactly()
    {
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Poisson, PoissonMean: 2);
        ObservedFrequencyBin[] bins = Enumerable.Range(0, 5).Select(k => new ObservedFrequencyBin(
            new GoodnessOfFitBinSpec(k.ToString(), k, k + 1, k), k == 0 ? 14 : 0))
            .Append(new ObservedFrequencyBin(new GoodnessOfFitBinSpec("5 or more", 5, null, IsUpperTail: true), 86)).ToArray();
        GoodnessOfFitTestResult result = _service.Test(new GoodnessOfFitTestRequest
        {
            Distribution = d, InputMode = GoodnessOfFitInputMode.ObservedFrequencyTable,
            FrequencyBins = bins, MinimumExpectedFrequency = 5
        });

        double[] expectedProbability =
        [
            Math.Exp(-2), 2 * Math.Exp(-2), 2 * Math.Exp(-2), 8d / 6 * Math.Exp(-2),
            16d / 24 * Math.Exp(-2), 1 - Math.Exp(-2) * (1 + 2 + 2 + 8d / 6 + 16d / 24)
        ];
        Assert.Equal(6, result.Bins.Count);
        for (int i = 0; i < 6; i++) Assert.Equal(expectedProbability[i], result.Bins[i].TheoreticalProbability, 11);
        Assert.Equal(1, expectedProbability.Sum(), 12);
        Assert.Equal(100, result.Bins.Sum(row => row.ExpectedFrequency), 10);
        Assert.Equal(100, result.Bins.Sum(row => row.ObservedFrequency));
    }

    [Fact]
    public void ReferenceD_LowExpectedAdjacentBinsAreMergedAndOriginalCategoriesRetained()
    {
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Categorical,
            CategoryProbabilities: [.01, .04, .1, .2, .3, .35]);
        long[] observed = [1, 4, 10, 20, 30, 35];
        GoodnessOfFitBinSpec[] specs = d.CategoryProbabilities!.Select((p, i) =>
            new GoodnessOfFitBinSpec($"Category {i}", i, i + 1, i, SuppliedProbability: p)).ToArray();
        GoodnessOfFitTestResult result = _service.Test(FrequencyRequest(d, observed, specs));

        Assert.True(result.Bins.Count < specs.Length);
        Assert.Contains(result.Bins, row => row.OriginalCategories.Count > 1);
        Assert.All(result.Bins.Where(row => row.TheoreticalProbability > 0), row => Assert.True(row.ExpectedFrequency >= 5));
        Assert.Equal(100, result.Bins.Sum(row => row.ObservedFrequency));
        Assert.Equal(100, result.Bins.Sum(row => row.ExpectedFrequency), 10);
    }

    [Fact]
    public void ReferenceE_FittedParametersDoNotReceiveUncalibratedPValueOrDegreesOfFreedom()
    {
        GoodnessOfFitTestResult result = _service.Test(new GoodnessOfFitTestRequest
        {
            Distribution = new GoodnessOfFitDistribution(GoodnessOfFitDistributionType.Exponential),
            ParameterMode = GoodnessOfFitParameterMode.EstimatedFromSample,
            Observations = Enumerable.Range(1, 100).Select(i => i / 50d).ToArray(),
            MinimumExpectedFrequency = 5
        });
        Assert.Equal(GoodnessOfFitValidity.InferenceUnavailable, result.Validity);
        Assert.Null(result.PValue);
        Assert.Null(result.CriticalValue);
        Assert.Null(result.DegreesOfFreedom);
        Assert.Null(result.RejectNullHypothesis);
        Assert.Contains(result.AssumptionsAndWarnings, warning => warning.Contains("parametric bootstrap", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FittedParametersFromGroupedCountsReportCalibrationUnavailable()
    {
        GoodnessOfFitTestResult result = _service.Test(new GoodnessOfFitTestRequest
        {
            Distribution = new GoodnessOfFitDistribution(GoodnessOfFitDistributionType.Poisson),
            ParameterMode = GoodnessOfFitParameterMode.EstimatedFromSample,
            InputMode = GoodnessOfFitInputMode.ObservedFrequencyTable,
            FrequencyBins = [
                new(new GoodnessOfFitBinSpec("0", 0, 1, 0), 20),
                new(new GoodnessOfFitBinSpec("1", 1, 2, 1), 30),
                new(new GoodnessOfFitBinSpec("2+", 2, null, IsUpperTail: true), 50)
            ]
        });
        Assert.Equal(GoodnessOfFitValidity.InferenceUnavailable, result.Validity);
        Assert.Null(result.PValue);
        Assert.Contains(result.AssumptionsAndWarnings, warning => warning.Contains("grouped frequencies", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ContinuousExponentialProbabilitiesAndAutomaticRawBinCountsAreConsistent()
    {
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Exponential, Rate: 2);
        Assert.Equal(1 - Math.Exp(-2), _cdf.IntervalProbability(d,
            new GoodnessOfFitBinSpec("[0,1)", 0, 1)), 12);
        Assert.Equal(Math.Exp(-2), _cdf.IntervalProbability(d,
            new GoodnessOfFitBinSpec("[1,+inf)", 1, null, IsUpperTail: true)), 12);
        double[] sample = Enumerable.Range(1, 100).Select(i => i / 100d).ToArray();
        GoodnessOfFitTestResult result = _service.Test(new GoodnessOfFitTestRequest
        {
            Distribution = d, Observations = sample, AutomaticBins = true
        });
        Assert.Equal(100, result.Bins.Sum(row => row.ObservedFrequency));
        Assert.Equal(100, result.Bins.Sum(row => row.ExpectedFrequency), 9);
    }

    [Fact]
    public void ContinuousCdfReferencesCoverUniformNormalTruncatedNormalAndErlang()
    {
        Assert.Equal(.5, _cdf.CumulativeProbability(new GoodnessOfFitDistribution(
            GoodnessOfFitDistributionType.Uniform, Minimum: 2, Maximum: 6), 4), 12);
        Assert.Equal(.5, _cdf.CumulativeProbability(new GoodnessOfFitDistribution(
            GoodnessOfFitDistributionType.Normal, Mean: 0, StandardDeviation: 1), 0), 12);
        Assert.Equal(0, _cdf.CumulativeProbability(new GoodnessOfFitDistribution(
            GoodnessOfFitDistributionType.PositiveTruncatedNormal, Mean: 2, StandardDeviation: .5), 0), 12);
        Assert.Equal(1 - 3 * Math.Exp(-2), _cdf.CumulativeProbability(new GoodnessOfFitDistribution(
            GoodnessOfFitDistributionType.Erlang, Rate: 1, ErlangShape: 2), 2), 12);
    }

    [Fact]
    public void ZeroProbabilityWithObservedCountReportsIncompatibilityWithoutDivisionByZero()
    {
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Categorical,
            CategoryProbabilities: [1, 0]);
        GoodnessOfFitBinSpec[] specs =
        [
            new("Supported", 0, 1, 0, SuppliedProbability: 1),
            new("Impossible", 1, 2, 1, SuppliedProbability: 0)
        ];
        GoodnessOfFitTestResult result = _service.Test(FrequencyRequest(d, [9, 1], specs));
        Assert.Equal(GoodnessOfFitValidity.NullModelIncompatible, result.Validity);
        Assert.True(double.IsPositiveInfinity(result.ChiSquareStatistic));
        Assert.True(result.RejectNullHypothesis);
        Assert.Null(result.PValue);
    }

    [Fact]
    public void InsufficientCountsAndInvalidInputsAreExplicitlyRejected()
    {
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Categorical, CategoryProbabilities: [.5, .5]);
        GoodnessOfFitBinSpec[] bins = [new("A", 0, 1, 0, SuppliedProbability: .5), new("B", 1, 2, 1, SuppliedProbability: .5)];
        GoodnessOfFitTestResult small = _service.Test(FrequencyRequest(d, [3, 3], bins));
        Assert.Equal(GoodnessOfFitValidity.InsufficientSampleSize, small.Validity);
        Assert.Null(small.PValue);
        Assert.Throws<ArgumentOutOfRangeException>(() => _service.Test(new GoodnessOfFitTestRequest
        {
            Distribution = d, Observations = [1], SignificanceLevel = 1
        }));
        Assert.Throws<ArgumentException>(() => _service.Test(new GoodnessOfFitTestRequest
        {
            Distribution = d, Observations = [0, 1, 2], AutomaticBins = true
        })); // three indexed categories observed for a two-category model
        Assert.Throws<ArgumentOutOfRangeException>(() => _cdf.CumulativeProbability(
            new GoodnessOfFitDistribution(GoodnessOfFitDistributionType.Exponential, Rate: 0), 1));
    }

    [Theory]
    [InlineData(GoodnessOfFitDistributionType.Deterministic)]
    [InlineData(GoodnessOfFitDistributionType.Empirical)]
    public void PointMassAndEmpiricalReferencesAreReportedAsNotApplicable(GoodnessOfFitDistributionType type)
    {
        GoodnessOfFitTestResult result = _service.Test(new GoodnessOfFitTestRequest
        {
            Distribution = new GoodnessOfFitDistribution(type), Observations = [1, 2, 3]
        });
        Assert.Equal(GoodnessOfFitValidity.NotApplicable, result.Validity);
        Assert.Null(result.PValue);
        Assert.Null(result.DegreesOfFreedom);
    }

    [Fact]
    public void IndependentSamplerUsesReproducibleSeparateStreamAndExistingDurationSamplers()
    {
        GoodnessOfFitDistribution d = new(GoodnessOfFitDistributionType.Gamma, Shape: 2, Scale: 3);
        IReadOnlyList<double> a = _service.GenerateIndependentSample(d, 1000, 777);
        IReadOnlyList<double> b = _service.GenerateIndependentSample(d, 1000, 777);
        Assert.Equal(a, b);
        Assert.All(a, value => Assert.True(double.IsFinite(value) && value > 0));
        Assert.InRange(a.Average(), 5.5, 6.5);
        Assert.Equal(1 - 2 * Math.Exp(-1), _cdf.CumulativeProbability(d, 3), 12);
    }

    [Fact]
    public void GoodnessOfFitServicesAreRegisteredWithEngineContainer()
    {
        IServiceCollection services = new ServiceCollection().AddQueueSimulatorEngine();
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IGoodnessOfFitService) &&
            descriptor.ImplementationType == typeof(GoodnessOfFitService));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IDistributionCdfService) &&
            descriptor.ImplementationType == typeof(DistributionCdfService));
    }

    private static GoodnessOfFitTestRequest FrequencyRequest(GoodnessOfFitDistribution distribution,
        IReadOnlyList<long> observed, IReadOnlyList<GoodnessOfFitBinSpec> specs) => new()
    {
        Distribution = distribution,
        InputMode = GoodnessOfFitInputMode.ObservedFrequencyTable,
        FrequencyBins = specs.Select((bin, index) => new ObservedFrequencyBin(bin, observed[index])).ToArray()
    };
}
