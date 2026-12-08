using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>Immutable steady-state theory results independent of DES execution.</summary>
public sealed record QueueingAnalysisResult
{
    public required QueueingModelType ModelType { get; init; }
    public required SchedulingDiscipline Discipline { get; init; }
    public required QueueStabilityStatus Stability { get; init; }
    public required int ServerCount { get; init; }
    public required QueueingAnalysisMetric ArrivalRate { get; init; }
    public required QueueingAnalysisMetric ServiceRatePerServer { get; init; }
    public required QueueingAnalysisMetric TotalServiceCapacity { get; init; }
    public required QueueingAnalysisMetric MeanInterarrivalTime { get; init; }
    public required QueueingAnalysisMetric MeanServiceTime { get; init; }
    public required QueueingAnalysisMetric ArrivalVariance { get; init; }
    public required QueueingAnalysisMetric ServiceVariance { get; init; }
    public required QueueingAnalysisMetric ArrivalSquaredCoefficientOfVariation { get; init; }
    public required QueueingAnalysisMetric ServiceSquaredCoefficientOfVariation { get; init; }
    public required QueueingAnalysisMetric TrafficIntensity { get; init; }
    public required QueueingAnalysisMetric ProbabilitySystemEmpty { get; init; }
    public required QueueingAnalysisMetric ProbabilityOfWaiting { get; init; }
    public required QueueingAnalysisMetric MeanWaitingTime { get; init; }
    public required QueueingAnalysisMetric MeanTurnaroundTime { get; init; }
    public required QueueingAnalysisMetric MeanQueueLength { get; init; }
    public required QueueingAnalysisMetric MeanNumberInSystem { get; init; }
    public required QueueingAnalysisMetric ExpectedBusyServers { get; init; }
    public required string MethodName { get; init; }
    public required IReadOnlyList<string> AssumptionsAndLimitations { get; init; }
    public required IReadOnlyList<PriorityClassAnalysisResult> PriorityClasses { get; init; }
    public required AnalysisValueStatus PriorityClassAnalysisStatus { get; init; }
    public required bool HasGeometricStationarySystemSize { get; init; }

    /// <summary>For stable M/M/1 (including its preemptive priority variant), P(N=n)=(1-rho)rho^n.</summary>
    public QueueingAnalysisMetric ProbabilityOfSystemSize(int n)
    {
        if (n < 0) throw new ArgumentOutOfRangeException(nameof(n));
        if (!HasGeometricStationarySystemSize || Stability != QueueStabilityStatus.Stable ||
            TrafficIntensity.Value is not double rho || ProbabilitySystemEmpty.Value is not double p0)
        {
            return Stability is QueueStabilityStatus.Critical or QueueStabilityStatus.Overloaded
                ? QueueingAnalysisMetric.NoFiniteSteadyState("No stationary system-size distribution exists.")
                : QueueingAnalysisMetric.Unavailable("A geometric stationary system-size distribution is not applicable.");
        }

        double probability = p0 * Math.Pow(rho, n);
        if (probability == 0 && p0 > 0 && rho > 0)
        {
            return QueueingAnalysisMetric.Unavailable("The positive probability underflows the finite floating-point representation.");
        }
        AnalysisValueStatus status = TrafficIntensity.Status == AnalysisValueStatus.Approximate ||
            ProbabilitySystemEmpty.Status == AnalysisValueStatus.Approximate
            ? AnalysisValueStatus.Approximate
            : AnalysisValueStatus.Exact;
        return double.IsFinite(probability)
            ? new QueueingAnalysisMetric(probability, status, "Probability of exactly n customers in the system, not in the queue.")
            : QueueingAnalysisMetric.Unavailable("The probability is outside the finite floating-point range.");
    }
}
