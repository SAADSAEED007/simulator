using QueueSimulator.Core.Enums;
using System.Collections.ObjectModel;

namespace QueueSimulator.Core.Models;

/// <summary>
/// Configuration for a discrete event queueing simulation run.
/// </summary>
public sealed class SimulationConfiguration
{
    public QueueingModelType ModelType { get; init; } = QueueingModelType.MM1;

    public int ServerCount { get; init; } = 1;

    public SchedulingDiscipline Discipline { get; init; } = SchedulingDiscipline.FirstComeFirstServed;

    /// <summary>Display and interpretation unit shared by all configured durations and rates.</summary>
    public string TimeUnitLabel { get; init; } = "simulation time units";

    /// <summary>
    /// Probability for each integer priority in stochastic priority disciplines.
    /// Lower values have higher priority. The explicit default is uniform over 1, 2, and 3.
    /// Manual customer priorities always come from the supplied dataset.
    /// </summary>
    public IReadOnlyDictionary<int, double> PriorityProbabilities { get; init; } =
        new ReadOnlyDictionary<int, double>(new Dictionary<int, double> { [1] = 1.0 / 3, [2] = 1.0 / 3, [3] = 1.0 / 3 });

    public int RandomSeed { get; init; } = 42;

    /// <summary>
    /// Maximum simulation horizon in simulation time units. Null means no time limit.
    /// </summary>
    public double? MaxSimulationTime { get; init; } = 100.0;

    /// <summary>
    /// Maximum number of customer arrivals to simulate. Null means no customer count limit.
    /// </summary>
    public int? MaxCustomers { get; init; }

    /// <summary>Preserves the Phase 2 demonstration convention when true; false samples the first interarrival.</summary>
    public bool FirstArrivalAtTimeZero { get; init; } = true;

    public ManualCustomerDataset? ManualCustomers { get; init; }

    public DistributionConfiguration ArrivalDistribution { get; init; } = new()
    {
        DistributionType = DistributionType.Exponential,
        Rate = 0.8
    };

    public DistributionConfiguration ServiceDistribution { get; init; } = new()
    {
        DistributionType = DistributionType.Exponential,
        Rate = 1.0
    };

    public void Validate()
    {
        ValidateCore(requireTermination: true);
    }

    /// <summary>Validates analytical inputs without requiring a DES termination condition.</summary>
    public void ValidateForAnalysis()
    {
        ValidateCore(requireTermination: false);
    }

    private void ValidateCore(bool requireTermination)
    {
        if (ServerCount < 1)
        {
            throw new ArgumentException("ServerCount must be at least 1.", nameof(ServerCount));
        }

        if (string.IsNullOrWhiteSpace(TimeUnitLabel))
        {
            throw new ArgumentException("TimeUnitLabel must be non-empty.", nameof(TimeUnitLabel));
        }

        bool stochasticPriorityAssignment = ManualCustomers is null && Discipline != SchedulingDiscipline.FirstComeFirstServed;
        if (stochasticPriorityAssignment &&
            (PriorityProbabilities is null || PriorityProbabilities.Count == 0 ||
             PriorityProbabilities.Any(pair => !double.IsFinite(pair.Value) || pair.Value < 0) ||
             !PriorityProbabilities.Values.Any(value => value > 0) ||
             Math.Abs(PriorityProbabilities.Values.Sum() - 1.0) > 1e-12))
        {
            throw new ArgumentException("PriorityProbabilities must contain non-negative finite probabilities, at least one positive value, and a total of 1.", nameof(PriorityProbabilities));
        }

        bool isSingleServerModel = ModelType is QueueingModelType.MM1 or QueueingModelType.MG1 or QueueingModelType.GG1;
        if (isSingleServerModel && ServerCount != 1)
        {
            throw new ArgumentException($"Model {ModelType} requires ServerCount to be 1.", nameof(ServerCount));
        }

        if (MaxSimulationTime is <= 0 || (MaxSimulationTime is double t && (double.IsNaN(t) || double.IsInfinity(t))))
        {
            throw new ArgumentException("MaxSimulationTime must be a finite value greater than 0 when specified.", nameof(MaxSimulationTime));
        }

        if (MaxCustomers is <= 0)
        {
            throw new ArgumentException("MaxCustomers must be greater than 0 when specified.", nameof(MaxCustomers));
        }

        if (requireTermination && MaxSimulationTime is null && MaxCustomers is null && ManualCustomers is null)
        {
            throw new ArgumentException("At least one termination criterion (MaxSimulationTime or MaxCustomers) must be specified.");
        }

        ManualCustomers?.Validate();

        // A finite manual run consumes only its supplied rows. It has no stochastic
        // steady-state theory, so neither execution nor analysis consumes these inputs.
        bool validateDistributionInputs = ManualCustomers is null;
        if (validateDistributionInputs)
        {
            ArgumentNullException.ThrowIfNull(ArrivalDistribution);
            ArgumentNullException.ThrowIfNull(ServiceDistribution);

            ArrivalDistribution.Validate(nameof(ArrivalDistribution));
            ServiceDistribution.Validate(nameof(ServiceDistribution));

            if (ManualCustomers is null)
            {
                ValidateModelDistributionCompatibility();
            }
        }
    }

    public QueueingStabilityInfo GetStabilityInfo(int serverCountOverride = 0)
    {
        double meanArrival = MeanOf(ArrivalDistribution);
        double meanService = MeanOf(ServiceDistribution);
        int servers = serverCountOverride > 0 ? serverCountOverride : ServerCount;
        double arrivalRate = 1.0 / meanArrival;
        double serviceRate = 1.0 / meanService;
        double rho = meanService / (servers * meanArrival);
        return new QueueingStabilityInfo(meanArrival, meanService, arrivalRate, serviceRate, rho, rho >= 1);
    }

    private void ValidateModelDistributionCompatibility()
    {
        bool arrivalExponential = ArrivalDistribution.DistributionType == DistributionType.Exponential;
        bool serviceExponential = ServiceDistribution.DistributionType == DistributionType.Exponential;
        bool singleServer = ModelType is QueueingModelType.MM1 or QueueingModelType.MG1 or QueueingModelType.GG1;
        bool generalArrival = IsConcreteArrivalDistribution(ArrivalDistribution.DistributionType);
        bool generalService = IsConcreteServiceDistribution(ServiceDistribution.DistributionType);

        if (ModelType is QueueingModelType.MM1 or QueueingModelType.MMC && (!arrivalExponential || !serviceExponential))
        {
            throw new ArgumentException($"{ModelType} requires exponential arrival and service distributions.");
        }
        if (ModelType is QueueingModelType.MG1 or QueueingModelType.MGC && (!arrivalExponential || !generalService))
        {
            throw new ArgumentException($"{ModelType} requires exponential arrivals and a supported service distribution.");
        }
        if (ModelType is QueueingModelType.GG1 or QueueingModelType.GGC && (!generalArrival || !generalService))
        {
            throw new ArgumentException($"{ModelType} requires supported arrival and service distributions.");
        }

        if (singleServer && ServerCount != 1)
        {
            throw new ArgumentException($"Model {ModelType} requires ServerCount to be 1.", nameof(ServerCount));
        }
    }

    private static bool IsConcreteArrivalDistribution(DistributionType type) =>
        type is DistributionType.Exponential or DistributionType.Deterministic or DistributionType.Uniform or
        DistributionType.Normal or DistributionType.Gamma or DistributionType.Erlang or DistributionType.Empirical or
        DistributionType.Poisson;

    private static bool IsConcreteServiceDistribution(DistributionType type) =>
        type is DistributionType.Exponential or DistributionType.Deterministic or DistributionType.Uniform or
        DistributionType.Normal or DistributionType.Gamma or DistributionType.Erlang or DistributionType.Empirical;

    private static double MeanOf(DistributionConfiguration configuration) => configuration.DistributionType switch
    {
        DistributionType.Exponential => 1.0 / configuration.Rate,
        DistributionType.Deterministic => configuration.Mean,
        DistributionType.Uniform => (configuration.Minimum + configuration.Maximum) / 2.0,
        DistributionType.Normal => configuration.Mean + configuration.StandardDeviation *
            NormalTruncationCorrection(configuration.Mean / configuration.StandardDeviation),
        DistributionType.Gamma => configuration.GammaShape > 0 && configuration.Scale > 0
            ? configuration.GammaShape * configuration.Scale
            : configuration.Mean,
        DistributionType.Erlang => configuration.Shape / configuration.Rate,
        DistributionType.Poisson => configuration.PoissonLambda * configuration.PoissonTimeStep,
        DistributionType.Empirical => configuration.Observations!.Average(),
        _ => throw new NotSupportedException("A concrete distribution is required for stability information.")
    };

    private static double NormalTruncationCorrection(double standardizedMean)
    {
        // Stable enough for configuration metadata; the sampler remains the source of generated values.
        double alpha = -standardizedMean;
        double phi = Math.Exp(-0.5 * alpha * alpha) / Math.Sqrt(2 * Math.PI);
        double survival = 0.5 * (1 + Erf(standardizedMean / Math.Sqrt(2)));
        return phi / Math.Max(survival, double.Epsilon);
    }

    private static double Erf(double x)
    {
        double sign = Math.Sign(x);
        x = Math.Abs(x);
        double t = 1.0 / (1.0 + 0.3275911 * x);
        double y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return sign * y;
    }
}

