using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace QueueSimulator.Tests;

public sealed class KolmogorovSmirnovTests
{
    private readonly DistributionCdfService _cdf = new();
    private readonly KolmogorovSmirnovTestService _service;

    public KolmogorovSmirnovTests() => _service = new(_cdf, new GoodnessOfFitService(_cdf));

    [Fact]
    public async Task ReferenceA_UniformSampleMatchesBothDiscrepanciesAndExactCalibration()
    {
        KolmogorovSmirnovTestResult result = await _service.TestAsync(Request([.1, .3, .5, .7, .9]));
        Assert.Equal(.1, result.DPlus, 12);
        Assert.Equal(.1, result.DMinus, 12);
        Assert.Equal(.1, result.Statistic, 12);
        Assert.Equal(1, result.PValue!.Value, 12);
        Assert.Equal(.563275, result.CriticalValue!.Value, 5);
        Assert.False(result.RejectNullHypothesis);
        Assert.Equal("Fail to reject the null hypothesis.", result.Decision);
        Assert.Equal("Exact finite-sample two-sided one-sample KS distribution (Durbin matrix with closed-form edge cases).", result.Method);
    }

    [Fact]
    public async Task ReferenceB_UpperTailSampleHasLargeDMinusAndExactSmallPValue()
    {
        KolmogorovSmirnovTestResult result = await _service.TestAsync(Request([.8, .85, .9, .95, .99]));
        Assert.Equal(.01, result.DPlus, 12);
        Assert.Equal(.8, result.DMinus, 12);
        Assert.Equal(.8, result.Statistic, 12);
        Assert.Equal(.00064, result.PValue!.Value, 12);
        Assert.True(result.RejectNullHypothesis);
        Assert.Equal("Reject the null hypothesis.", result.Decision);
    }

    [Theory]
    [InlineData(GoodnessOfFitDistributionType.Poisson)]
    [InlineData(GoodnessOfFitDistributionType.Deterministic)]
    [InlineData(GoodnessOfFitDistributionType.Empirical)]
    [InlineData(GoodnessOfFitDistributionType.Categorical)]
    public async Task ClassicalKsRejectsNonContinuousReferenceModels(GoodnessOfFitDistributionType type)
    {
        KolmogorovSmirnovTestResult result = await _service.TestAsync(Request([1, 2, 3]) with
        {
            Distribution = new GoodnessOfFitDistribution(type)
        });
        Assert.Equal(GoodnessOfFitValidity.NotApplicable, result.Validity);
        Assert.Null(result.PValue);
        Assert.Null(result.CriticalValue);
        Assert.Null(result.RejectNullHypothesis);
    }

    [Fact]
    public async Task GroupedFrequenciesAreNotTreatedAsRawContinuousObservations()
    {
        KolmogorovSmirnovTestResult result = await _service.TestAsync(Request([]) with
        {
            InputMode = GoodnessOfFitInputMode.ObservedFrequencyTable
        });
        Assert.Equal(GoodnessOfFitValidity.NotApplicable, result.Validity);
        Assert.Null(result.PValue);
    }

    [Fact]
    public async Task TiesAreRetainedAndExplicitlyReported()
    {
        KolmogorovSmirnovTestResult result = await _service.TestAsync(Request([.2, .2, .5, .8]));
        Assert.True(result.ContainsTies);
        Assert.Contains(result.AssumptionsAndWarnings, warning => warning.Contains("Tied observations", StringComparison.Ordinal));
        Assert.Equal(4, result.Points.Count);
        Assert.Equal([.2, .2, .5, .8], result.Points.Select(point => point.SortedObservation));
        Assert.Equal(0, result.Points[0].LowerEmpiricalCdf);
        Assert.Equal(0, result.Points[1].LowerEmpiricalCdf);
        Assert.Equal(.5, result.Points[0].UpperEmpiricalCdf);
        Assert.Equal(.5, result.Points[1].UpperEmpiricalCdf);
        Assert.Equal(result.Points[0].DPlusContribution, result.Points[1].DPlusContribution);
        Assert.Equal(result.Points[0].DMinusContribution, result.Points[1].DMinusContribution);
    }

    [Fact]
    public async Task InvalidAndNonFiniteInputIsRejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.TestAsync(Request([.2, double.NaN])));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _service.TestAsync(Request([.2]) with { SignificanceLevel = 0 }));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.TestAsync(Request([])));
    }

    [Fact]
    public async Task CdfSupportBoundariesMonotonicityAndExtremesRemainValid()
    {
        GoodnessOfFitDistribution[] distributions =
        [
            new(GoodnessOfFitDistributionType.Exponential, Rate: 2),
            new(GoodnessOfFitDistributionType.Uniform, Minimum: -1, Maximum: 2),
            new(GoodnessOfFitDistributionType.Normal, Mean: 0, StandardDeviation: 1),
            new(GoodnessOfFitDistributionType.PositiveTruncatedNormal, Mean: 2, StandardDeviation: .5),
            new(GoodnessOfFitDistributionType.Gamma, Shape: 2, Scale: 3),
            new(GoodnessOfFitDistributionType.Erlang, ErlangShape: 3, Rate: 2)
        ];
        foreach (GoodnessOfFitDistribution distribution in distributions)
        {
            double[] values = [-1e100, -100, -1, 0, 1, 10, 100, 1e100];
            double[] cdfs = values.Select(value => _cdf.CumulativeProbability(distribution, value)).ToArray();
            Assert.All(cdfs, cdf => Assert.InRange(cdf, 0, 1));
            Assert.Equal(cdfs.Order(), cdfs);
            Assert.Equal(1, cdfs[^1], 12);
        }
        Assert.Equal(0, _cdf.CumulativeProbability(distributions[0], 0));
        Assert.Equal(0, _cdf.CumulativeProbability(distributions[3], 0));
        Assert.Equal(0, _cdf.CumulativeProbability(distributions[4], 0));
    }

    [Fact]
    public async Task EstimatedNormalParametersUseReproducibleRefittedParametricBootstrap()
    {
        double[] values = [-1.8, -1.2, -.9, -.5, -.2, .1, .2, .4, .7, 1.1, 1.4, 2.2];
        KolmogorovSmirnovTestRequest request = Request(values) with
        {
            Distribution = new GoodnessOfFitDistribution(
                GoodnessOfFitDistributionType.Normal, Mean: 0, StandardDeviation: 1),
            ParameterMode = GoodnessOfFitParameterMode.EstimatedFromSample,
            BootstrapReplications = 99,
            BootstrapSeed = 73
        };
        KolmogorovSmirnovTestResult first = await _service.TestAsync(request);
        KolmogorovSmirnovTestResult second = await _service.TestAsync(request);
        Assert.Equal(GoodnessOfFitValidity.Valid, first.Validity);
        Assert.Equal(99, first.BootstrapReplications);
        Assert.Equal(first.PValue, second.PValue);
        Assert.Equal(first.CriticalValue, second.CriticalValue);
        Assert.Equal(first.MonteCarloStandardError, second.MonteCarloStandardError);
        Assert.Contains("refitted", first.Method, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(first.MonteCarloStandardError);
        Assert.True(double.IsFinite(first.MonteCarloStandardError.Value));
        // A plus-one bootstrap estimate can equal one at the boundary; in
        // that valid case its binomial standard-error estimate is exactly zero.
    }

    [Fact]
    public async Task UnsupportedEstimatedUniformReportsInferenceUnavailable()
    {
        KolmogorovSmirnovTestResult result = await _service.TestAsync(Request([.1, .2, .3, .4]) with
        {
            ParameterMode = GoodnessOfFitParameterMode.EstimatedFromSample,
            BootstrapReplications = 10
        });
        Assert.Equal(GoodnessOfFitValidity.InferenceUnavailable, result.Validity);
        Assert.Null(result.PValue);
        Assert.Null(result.RejectNullHypothesis);
    }

    [Fact]
    public async Task CancellationIsObservedDuringBootstrap()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _service.TestAsync(
            Request([.1, .2, .3, .4, .5]) with
            {
                ParameterMode = GoodnessOfFitParameterMode.EstimatedFromSample,
                BootstrapReplications = 100
            }, cancellation.Token));
    }

    [Fact]
    public void ServiceIsRegisteredInEngineContainer()
    {
        IServiceCollection registrations = new ServiceCollection().AddQueueSimulatorEngine();
        Assert.Contains(registrations, item => item.ServiceType == typeof(IKolmogorovSmirnovTestService) &&
            item.ImplementationType == typeof(KolmogorovSmirnovTestService));
    }

    private static KolmogorovSmirnovTestRequest Request(IReadOnlyList<double> values) => new()
    {
        Distribution = new GoodnessOfFitDistribution(GoodnessOfFitDistributionType.Uniform, Minimum: 0, Maximum: 1),
        Observations = values,
        InputMode = GoodnessOfFitInputMode.RawObservations
    };
}
