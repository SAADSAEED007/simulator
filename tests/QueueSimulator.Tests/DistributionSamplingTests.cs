using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Random;

namespace QueueSimulator.Tests;

public sealed class DistributionSamplingTests
{
    [Fact]
    public void ExponentialMomentsMatchRateParameterization()
    {
        var sampler = new ExponentialSampler(0.1);

        Assert.Equal(10, sampler.Moments.Mean, 10);
        Assert.Equal(100, sampler.Moments.Variance, 10);
        Assert.Equal(1, sampler.Moments.SquaredCoefficientOfVariation, 10);
    }

    [Theory]
    [InlineData(7, 9, 8, 1.0 / 3.0)]
    [InlineData(10, 20, 15, 100.0 / 12.0)]
    public void UniformMomentsMatchReferenceValues(double minimum, double maximum, double mean, double variance)
    {
        var sampler = new UniformSampler(minimum, maximum);

        Assert.Equal(mean, sampler.Moments.Mean, 10);
        Assert.Equal(variance, sampler.Moments.Variance, 10);
    }

    [Fact]
    public void GammaMeanVarianceConversionPreservesNonIntegerShape()
    {
        IDistributionSampler sampler = DistributionSamplerFactory.Create(new DistributionConfiguration
        {
            DistributionType = DistributionType.Gamma,
            Mean = 7.5,
            Variance = 40
        });

        Assert.Equal(7.5, sampler.Moments.Mean, 10);
        Assert.Equal(40, sampler.Moments.Variance, 10);
        Assert.Equal(1.40625, sampler.Moments.Mean * sampler.Moments.Mean / sampler.Moments.Variance, 10);
    }

    [Theory]
    [InlineData(1, 2, 0.5, 0.25)]
    [InlineData(5, 2, 2.5, 1.25)]
    public void ErlangMomentsMatchShapeAndRate(int shape, double rate, double mean, double variance)
    {
        var sampler = new ErlangSampler(shape, rate);

        Assert.Equal(mean, sampler.Moments.Mean, 10);
        Assert.Equal(variance, sampler.Moments.Variance, 10);
    }

    [Fact]
    public void DeterministicAndEmpiricalSamplersExposeCorrectMoments()
    {
        var deterministic = new DeterministicSampler(4);
        var empirical = new EmpiricalSampler([2, 4, 6]);

        Assert.Equal(4, deterministic.Sample(new SeededRandomSource(1)), 10);
        Assert.Equal(4, deterministic.Moments.Mean, 10);
        Assert.Equal(0, deterministic.Moments.Variance, 10);
        Assert.Equal(4, empirical.Moments.Mean, 10);
        Assert.Equal(8.0 / 3.0, empirical.Moments.Variance, 10);
    }

    [Fact]
    public void SupportedSamplersProducePositiveFiniteValuesAndAreReproducible()
    {
        IDistributionSampler[] first =
        [
            new UniformSampler(1, 2),
            new NormalSampler(4, 1.5),
            new GammaSampler(0.5, 2),
            new GammaSampler(2.5, 1),
            new ErlangSampler(3, 2),
            new EmpiricalSampler([1, 2, 3])
        ];
        IDistributionSampler[] second =
        [
            new UniformSampler(1, 2),
            new NormalSampler(4, 1.5),
            new GammaSampler(0.5, 2),
            new GammaSampler(2.5, 1),
            new ErlangSampler(3, 2),
            new EmpiricalSampler([1, 2, 3])
        ];
        var random1 = new SeededRandomSource(123);
        var random2 = new SeededRandomSource(123);

        for (int i = 0; i < first.Length; i++)
        {
            double value1 = first[i].Sample(random1);
            double value2 = second[i].Sample(random2);
            Assert.True(double.IsFinite(value1) && value1 > 0);
            Assert.Equal(value1, value2, 12);
        }
    }

    [Fact]
    public void PositiveTruncatedNormalHasFiniteMomentsAndSamplesAtWideScales()
    {
        var sampler = new NormalSampler(1e100, 1e99);
        DistributionMoments moments = sampler.Moments;
        var random = new SeededRandomSource(904);

        Assert.True(double.IsFinite(moments.Mean) && moments.Mean > 0);
        Assert.True(double.IsFinite(moments.Variance) && moments.Variance > 0);
        for (int i = 0; i < 100; i++)
        {
            double sample = sampler.Sample(random);
            Assert.True(double.IsFinite(sample) && sample > 0);
        }
    }

    [Fact]
    public void InvalidRandomBoundaryIsRejected()
    {
        var sampler = new ExponentialSampler(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => sampler.Sample(new FixedRandom(double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => sampler.Sample(new FixedRandom(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => sampler.Sample(new FixedRandom(-1)));
    }

    [Fact]
    public void FactoryConstructsEveryConcreteDistributionAndRejectsGeneralCategory()
    {
        DistributionConfiguration[] configurations =
        [
            new() { DistributionType = DistributionType.Exponential, Rate = 1 },
            new() { DistributionType = DistributionType.Deterministic, Mean = 2 },
            new() { DistributionType = DistributionType.Uniform, Minimum = 1, Maximum = 2 },
            new() { DistributionType = DistributionType.Normal, Mean = 4, StandardDeviation = 1 },
            new() { DistributionType = DistributionType.Gamma, Mean = 5, Variance = 20 },
            new() { DistributionType = DistributionType.Erlang, Shape = 2, Rate = 1 },
            new() { DistributionType = DistributionType.Poisson, PoissonLambda = 1.8 },
            new() { DistributionType = DistributionType.Empirical, Observations = [1, 2, 3] }
        ];

        foreach (DistributionConfiguration configuration in configurations)
        {
            Assert.Equal(configuration.DistributionType,
                DistributionSamplerFactory.Create(configuration).DistributionType);
        }

        Assert.Throws<NotSupportedException>(() => DistributionSamplerFactory.Create(
            new DistributionConfiguration { DistributionType = DistributionType.General }));
    }

    [Theory]
    [InlineData(1.8, .65, 2)]
    [InlineData(2.8, .8, 4)]
    [InlineData(1.8, 0, 0)]
    public void PoissonInverseCdfUsesTheSmallestSupportValueWhoseCdfReachesTheDraw(
        double lambda, double draw, int expected)
    {
        var sampler = new PoissonInterarrivalSampler(lambda);

        Assert.Equal(expected, sampler.Sample(new FixedRandom(draw)));
    }

    [Fact]
    public void PoissonMomentsIncludeTheDiscreteTimeStepScale()
    {
        var sampler = new PoissonInterarrivalSampler(2.8, .25);

        Assert.Equal(.7, sampler.Moments.Mean, 12);
        Assert.Equal(.175, sampler.Moments.Variance, 12);
        Assert.Equal(Math.Sqrt(.175), sampler.Moments.StandardDeviation, 12);
    }

    [Fact]
    public void PoissonSamplingHasExpectedMeanAndVarianceAndCanReturnZero()
    {
        var sampler = new PoissonInterarrivalSampler(1.8);
        var random = new SeededRandomSource(96024);
        const int count = 100_000;
        double[] values = Enumerable.Range(0, count).Select(_ => sampler.Sample(random)).ToArray();
        double mean = values.Average();
        double variance = values.Select(value => (value - mean) * (value - mean)).Average();

        Assert.Contains(0, values);
        Assert.InRange(mean, 1.78, 1.82);
        Assert.InRange(variance, 1.76, 1.84);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(700.0001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void PoissonSamplerRejectsUnsupportedLambda(double lambda)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PoissonInterarrivalSampler(lambda));
        Assert.Throws<ArgumentException>(() => new DistributionConfiguration
        {
            DistributionType = DistributionType.Poisson,
            PoissonLambda = lambda
        }.Validate("arrival"));
    }

    [Fact]
    public void PoissonSamplerIsSeedReproducibleAndRejectsInvalidUniformDraws()
    {
        var first = new PoissonInterarrivalSampler(2.8);
        var second = new PoissonInterarrivalSampler(2.8);
        var random1 = new SeededRandomSource(8142);
        var random2 = new SeededRandomSource(8142);

        for (int i = 0; i < 100; i++)
            Assert.Equal(first.Sample(random1), second.Sample(random2));

        Assert.Throws<ArgumentOutOfRangeException>(() => first.Sample(new FixedRandom(double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.Sample(new FixedRandom(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.Sample(new FixedRandom(-1)));
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    public void PoissonConfigurationRejectsTimeStepsWithUnrepresentableEffectiveMoments(double timeStep)
    {
        Assert.Throws<ArgumentException>(() => new DistributionConfiguration
        {
            DistributionType = DistributionType.Poisson,
            PoissonLambda = timeStep == double.Epsilon ? double.Epsilon : 1.8,
            PoissonTimeStep = timeStep
        }.Validate("arrival"));
    }

    [Fact]
    public void MaximumSupportedPoissonLambdaSamplesWithinTheBoundedInverseCdf()
    {
        var sampler = new PoissonInterarrivalSampler(PoissonInterarrivalSampler.MaximumLambda);

        double sample = sampler.Sample(new FixedRandom(.5));

        Assert.True(double.IsFinite(sample));
        Assert.InRange(sample, 650, 750);
    }

    [Fact]
    public void ManualDatasetValidatesOrderIdsAndPositiveService()
    {
        var dataset = new ManualCustomerDataset(
        [
            new ManualCustomerRecord(1, 0, 2),
            new ManualCustomerRecord(2, 0, 1),
            new ManualCustomerRecord(3, 2, 3)
        ]);

        Assert.Equal(3, dataset.Customers.Count);
        Assert.Throws<ArgumentException>(() => new ManualCustomerDataset(
            [new ManualCustomerRecord(1, 2, 1), new ManualCustomerRecord(2, 1, 1)]));
        Assert.Throws<ArgumentException>(() => new ManualCustomerDataset(
            [new ManualCustomerRecord(1, 0, 0)]));
    }

    [Fact]
    public void AllSixQueueingModelsValidateTheirDistributionMatrix()
    {
        var exponential = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 1 };
        var uniform = new DistributionConfiguration { DistributionType = DistributionType.Uniform, Minimum = 1, Maximum = 2 };

        foreach (QueueingModelType model in Enum.GetValues<QueueingModelType>())
        {
            var config = new SimulationConfiguration
            {
                ModelType = model,
                ServerCount = model is QueueingModelType.MM1 or QueueingModelType.MG1 or QueueingModelType.GG1 ? 1 : 3,
                ArrivalDistribution = model is QueueingModelType.MM1 or QueueingModelType.MMC or QueueingModelType.MG1 or QueueingModelType.MGC ? exponential : uniform,
                ServiceDistribution = model is QueueingModelType.MM1 or QueueingModelType.MMC ? exponential : uniform,
                MaxCustomers = 1,
                MaxSimulationTime = null
            };

            config.Validate();
        }

        var invalid = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            ArrivalDistribution = uniform,
            ServiceDistribution = exponential,
            MaxCustomers = 1,
            MaxSimulationTime = null
        };
        Assert.Throws<ArgumentException>(() => invalid.Validate());
    }

    [Fact]
    public void CourseConfigurationsExposeExpectedStabilityInformation()
    {
        var config = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MMC,
            ServerCount = 3,
            ArrivalDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 12 },
            ServiceDistribution = new DistributionConfiguration { DistributionType = DistributionType.Exponential, Rate = 6 },
            MaxCustomers = 1,
            MaxSimulationTime = null
        };

        QueueingStabilityInfo stability = config.GetStabilityInfo();

        Assert.Equal(1.0 / 12, stability.MeanInterarrivalTime, 10);
        Assert.Equal(1.0 / 6, stability.MeanServiceTime, 10);
        Assert.Equal(2.0 / 3.0, stability.TrafficIntensity, 10);
        Assert.False(stability.IsOverloaded);
    }

    private sealed class FixedRandom(double value) : IRandomSource
    {
        public double NextDouble() => value;

        public int NextInt(int minValue, int maxValue) => minValue;
    }
}
