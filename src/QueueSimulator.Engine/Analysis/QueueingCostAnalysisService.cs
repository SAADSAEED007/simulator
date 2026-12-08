using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Analysis;

/// <summary>Economic calculations over the existing queueing analysis service; no queueing formulas are duplicated.</summary>
public sealed class QueueingCostAnalysisService(IQueueingAnalysisService queueingAnalysis) : IQueueingCostAnalysisService
{
    private readonly IQueueingAnalysisService _queueingAnalysis =
        queueingAnalysis ?? throw new ArgumentNullException(nameof(queueingAnalysis));

    public QueueCostOptimizationResult Optimize(QueueCostOptimizationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.QueueConfiguration);
        ArgumentNullException.ThrowIfNull(request.CandidateServerCounts);
        ValidateCosts(request.Costs);
        ValidateUnit(request.QueueConfiguration, request.Costs);
        if (request.QueueConfiguration.ManualCustomers is not null)
            throw new ArgumentException("Steady-state cost optimization requires a stochastic queue configuration, not a finite manual dataset.", nameof(request));
        if (request.CandidateServerCounts.Count == 0 || request.CandidateServerCounts.Any(count => count < 1))
            throw new ArgumentException("At least one positive candidate server count is required.", nameof(request));

        int[] serverCounts = request.CandidateServerCounts.Distinct().Order().ToArray();
        var rows = new List<QueueCostCandidateResult>(serverCounts.Length);
        foreach (int count in serverCounts)
        {
            SimulationConfiguration candidateConfiguration = WithServerCount(request.QueueConfiguration, count);
            QueueingAnalysisResult analysis = _queueingAnalysis.Analyze(candidateConfiguration);
            rows.Add(Evaluate(candidateConfiguration.ModelType.ToString(), analysis,
                request.Costs, candidateConfiguration.ServerCount, totalOperatingCostRate: null));
        }

        QueueCostCandidateResult[] eligible = rows.Where(row => row.IsOptimizationEligible).ToArray();
        if (eligible.Length == 0)
        {
            return new QueueCostOptimizationResult(request.Costs, rows.AsReadOnly(), null, [],
                $"Bounded search over server counts {serverCounts[0]} through {serverCounts[^1]}; critical, overloaded, and analytically unavailable candidates are excluded.",
                "No stable candidate with finite analytical cost was found in the selected server-count range.");
        }

        double minimum = eligible.Min(row => row.TotalCostRate!.Value);
        double tolerance = Math.Max(1, Math.Abs(minimum)) * 1e-12;
        int[] winners = eligible.Where(row => Math.Abs(row.TotalCostRate!.Value - minimum) <= tolerance)
            .Select(row => row.ServerCount).Order().ToArray();
        string recommendation = winners.Length == 1
            ? $"Minimum-cost stable candidate in the evaluated range: C={winners[0]} at {minimum:G8} {request.Costs.CurrencyLabel}/{request.Costs.TimeUnitLabel}."
            : $"Equal-cost minimum among stable candidates in the evaluated range: C={string.Join(", ", winners)} at {minimum:G8} {request.Costs.CurrencyLabel}/{request.Costs.TimeUnitLabel}.";
        return new QueueCostOptimizationResult(request.Costs, rows.AsReadOnly(), minimum, winners,
            $"Bounded search over server counts {serverCounts[0]} through {serverCounts[^1]}; this result is not a global optimum outside the evaluated range.",
            recommendation);
    }

    public IReadOnlyList<QueueCostAlternativeResult> CompareAlternatives(
        IEnumerable<QueueCostAlternative> alternatives,
        QueueCostParameters costs)
    {
        ArgumentNullException.ThrowIfNull(alternatives);
        ValidateCosts(costs);
        var results = new List<QueueCostAlternativeResult>();
        foreach (QueueCostAlternative alternative in alternatives)
        {
            ArgumentNullException.ThrowIfNull(alternative);
            ArgumentNullException.ThrowIfNull(alternative.Configuration);
            if (string.IsNullOrWhiteSpace(alternative.Name))
                throw new ArgumentException("Every equipment alternative needs a name.", nameof(alternatives));
            if (alternative.Configuration.ManualCustomers is not null)
                throw new ArgumentException($"Alternative '{alternative.Name}' must use a stochastic configuration.", nameof(alternatives));
            ValidateUnit(alternative.Configuration, costs);
            ValidateNonnegativeFinite(alternative.OperatingCostPerServerPerTimeUnit,
                nameof(alternative.OperatingCostPerServerPerTimeUnit));
            if (alternative.TotalOperatingCostPerTimeUnit is double directTotal)
                ValidateNonnegativeFinite(directTotal, nameof(alternative.TotalOperatingCostPerTimeUnit));

            QueueingAnalysisResult analysis = _queueingAnalysis.Analyze(alternative.Configuration);
            double? totalOperating = alternative.TotalOperatingCostPerTimeUnit ??
                FiniteProduct(alternative.OperatingCostPerServerPerTimeUnit, alternative.Configuration.ServerCount);
            if (!totalOperating.HasValue)
                throw new ArgumentException($"Operating cost for '{alternative.Name}' exceeds the numeric range.", nameof(alternatives));
            results.Add(ToAlternativeResult(alternative.Name, analysis, costs,
                alternative.Configuration.ServerCount, totalOperating.Value));
        }
        return results.AsReadOnly();
    }

    public ObservedQueueCostResult CalculateObservedCost(
        SimulationStatistics statistics,
        int serverCount,
        QueueCostParameters costs)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        ValidateCosts(costs);
        if (serverCount < 1) throw new ArgumentOutOfRangeException(nameof(serverCount), "Server count must be positive.");
        double horizon = statistics.TotalSimulationTime;
        if (!double.IsFinite(horizon) || horizon < 0)
            throw new ArgumentOutOfRangeException(nameof(statistics), "Observation duration must be finite and non-negative.");

        double queueArea = ValidateArea(statistics.TimeWeightedAverageQueueLength, horizon, "queue");
        double systemArea = ValidateArea(statistics.TimeWeightedAverageNumberInSystem, horizon, "system");
        double operating = CheckedProduct(serverCount, costs.ServerOperatingCostPerServerTimeUnit, horizon, "operating cost");
        double queueCost = CheckedProduct(costs.QueueWaitingCostPerCustomerTimeUnit, queueArea, "queue-waiting cost");
        double systemCost = CheckedProduct(costs.TimeInSystemCostPerCustomerTimeUnit, systemArea, "time-in-system cost");
        double applicable = costs.CostMode == QueueCostMode.QueueWaiting ? queueCost : systemCost;
        double total = operating + applicable;
        if (!double.IsFinite(total)) throw new ArgumentOutOfRangeException(nameof(costs), "Accumulated cost exceeds the numeric range.");

        return new ObservedQueueCostResult(horizon, queueArea, systemArea, operating, queueCost,
            systemCost, applicable, total, horizon > 0 ? total / horizon : null,
            costs.CurrencyLabel, costs.TimeUnitLabel);
    }

    private QueueCostCandidateResult Evaluate(string name, QueueingAnalysisResult analysis,
        QueueCostParameters costs, int serverCount, double? totalOperatingCostRate)
    {
        double operating = totalOperatingCostRate ??
            FiniteProduct(serverCount, costs.ServerOperatingCostPerServerTimeUnit)
            ?? throw new ArgumentOutOfRangeException(nameof(costs), $"Operating cost for {name} exceeds the numeric range.");
        double? wq = analysis.MeanWaitingTime.Value;
        double? w = analysis.MeanTurnaroundTime.Value;
        double? lq = analysis.MeanQueueLength.Value;
        double? l = analysis.MeanNumberInSystem.Value;
        bool stable = analysis.Stability == QueueStabilityStatus.Stable;
        double? delayMetric = costs.CostMode == QueueCostMode.QueueWaiting ? lq : l;
        double? delayRate = stable && delayMetric.HasValue
            ? FiniteProduct(delayMetric.Value, SelectedDelayCost(costs))
            : null;
        double? totalRate = delayRate.HasValue && double.IsFinite(operating + delayRate.Value)
            ? operating + delayRate.Value
            : null;

        AnalysisValueStatus classification = RelevantClassification(analysis, costs.CostMode);
        var warnings = new List<string>();
        if (!stable)
            warnings.Add($"Excluded from steady-state cost optimization: {analysis.Stability} configurations have no finite stationary customer-delay cost.");
        else if (!delayRate.HasValue)
            warnings.Add("Customer-delay or total cost is unavailable because the analytical value is unavailable or exceeds the numeric range.");
        if (classification == AnalysisValueStatus.Approximate)
            warnings.Add($"Cost values use an approximation: {analysis.MethodName}.");
        if (classification is AnalysisValueStatus.Unavailable or AnalysisValueStatus.NoFiniteSteadyState && stable)
            warnings.Add("The required analytical cost metric is unavailable.");

        return new QueueCostCandidateResult(serverCount, analysis.TrafficIntensity.Value,
            analysis.Stability, wq, w, lq, l, operating, delayRate, totalRate, classification,
            stable && totalRate.HasValue, analysis.MethodName, warnings.AsReadOnly());
    }

    private QueueCostAlternativeResult ToAlternativeResult(string name, QueueingAnalysisResult analysis,
        QueueCostParameters costs, int serverCount, double operating)
    {
        QueueCostCandidateResult evaluated = Evaluate(name, analysis, costs, serverCount, operating);
        return new QueueCostAlternativeResult(name, serverCount, evaluated.OfferedTrafficIntensity,
            evaluated.Stability, evaluated.MeanWaitingTime, evaluated.MeanTimeInSystem,
            evaluated.MeanQueueLength, evaluated.MeanNumberInSystem, evaluated.OperatingCostRate,
            evaluated.CustomerDelayCostRate, evaluated.TotalCostRate, evaluated.Classification,
            evaluated.MethodName, evaluated.Warnings);
    }

    private static AnalysisValueStatus RelevantClassification(QueueingAnalysisResult analysis, QueueCostMode mode)
    {
        AnalysisValueStatus relevant = mode == QueueCostMode.QueueWaiting
            ? analysis.MeanQueueLength.Status
            : analysis.MeanNumberInSystem.Status;
        if (analysis.TrafficIntensity.Status == AnalysisValueStatus.Approximate || relevant == AnalysisValueStatus.Approximate)
            return AnalysisValueStatus.Approximate;
        return relevant;
    }

    private static double SelectedDelayCost(QueueCostParameters costs) =>
        costs.CostMode == QueueCostMode.QueueWaiting
            ? costs.QueueWaitingCostPerCustomerTimeUnit
            : costs.TimeInSystemCostPerCustomerTimeUnit;

    private static SimulationConfiguration WithServerCount(SimulationConfiguration config, int serverCount) => new()
    {
        ModelType = config.ModelType,
        ServerCount = serverCount,
        Discipline = config.Discipline,
        TimeUnitLabel = config.TimeUnitLabel,
        PriorityProbabilities = config.PriorityProbabilities,
        RandomSeed = config.RandomSeed,
        MaxSimulationTime = config.MaxSimulationTime,
        MaxCustomers = config.MaxCustomers,
        FirstArrivalAtTimeZero = config.FirstArrivalAtTimeZero,
        ManualCustomers = config.ManualCustomers,
        ArrivalDistribution = config.ArrivalDistribution,
        ServiceDistribution = config.ServiceDistribution
    };

    private static void ValidateCosts(QueueCostParameters costs)
    {
        ArgumentNullException.ThrowIfNull(costs);
        ValidateNonnegativeFinite(costs.ServerOperatingCostPerServerTimeUnit,
            nameof(costs.ServerOperatingCostPerServerTimeUnit));
        ValidateNonnegativeFinite(costs.QueueWaitingCostPerCustomerTimeUnit,
            nameof(costs.QueueWaitingCostPerCustomerTimeUnit));
        ValidateNonnegativeFinite(costs.TimeInSystemCostPerCustomerTimeUnit,
            nameof(costs.TimeInSystemCostPerCustomerTimeUnit));
        if (string.IsNullOrWhiteSpace(costs.CurrencyLabel))
            throw new ArgumentException("Currency label must be provided.", nameof(costs));
        if (string.IsNullOrWhiteSpace(costs.TimeUnitLabel))
            throw new ArgumentException("Time-unit label must be provided.", nameof(costs));
        if (!Enum.IsDefined(costs.CostMode))
            throw new ArgumentOutOfRangeException(nameof(costs), "Unsupported cost mode.");
    }

    private static void ValidateUnit(SimulationConfiguration configuration, QueueCostParameters costs)
    {
        if (!string.Equals(configuration.TimeUnitLabel, costs.TimeUnitLabel, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Cost rates use '{costs.TimeUnitLabel}' but the queue configuration uses '{configuration.TimeUnitLabel}'. Convert inputs or choose matching units.", nameof(costs));
    }

    private static double ValidateArea(double average, double horizon, string name)
    {
        if (!double.IsFinite(average) || average < 0)
            throw new ArgumentOutOfRangeException(nameof(average), $"Observed {name} length must be finite and non-negative.");
        double area = average * horizon;
        if (!double.IsFinite(area)) throw new ArgumentOutOfRangeException(nameof(average), $"Observed {name} area exceeds the numeric range.");
        return area;
    }

    private static double? FiniteProduct(params double[] factors)
    {
        double product = 1;
        foreach (double factor in factors) product *= factor;
        return double.IsFinite(product) ? product : null;
    }

    private static double CheckedProduct(double first, double second, string name)
    {
        double product = first * second;
        if (!double.IsFinite(product)) throw new ArgumentOutOfRangeException(name, $"{name} exceeds the numeric range.");
        return product;
    }

    private static double CheckedProduct(double first, double second, double third, string name)
    {
        double product = first * second * third;
        if (!double.IsFinite(product)) throw new ArgumentOutOfRangeException(name, $"{name} exceeds the numeric range.");
        return product;
    }

    private static void ValidateNonnegativeFinite(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0)
            throw new ArgumentOutOfRangeException(name, value, "Cost rates must be finite and non-negative.");
    }
}
