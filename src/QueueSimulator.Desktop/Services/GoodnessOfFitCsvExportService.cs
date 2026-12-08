using System.Globalization;
using System.IO;
using System.Text;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.Services;

public sealed class GoodnessOfFitCsvExportService
{
    public void Export(string path, GoodnessOfFitTestResult result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(result);
        var rows = new List<string>
        {
            "Category,Observed frequency,Theoretical probability,Expected frequency,Difference,Squared difference,Chi-square contribution,Original categories"
        };
        rows.AddRange(result.Bins.Select(bin => string.Join(",", Q(bin.Category), N(bin.ObservedFrequency),
            N(bin.TheoreticalProbability), N(bin.ExpectedFrequency), N(bin.Difference), N(bin.SquaredDifference),
            N(bin.ChiSquareContribution), Q(string.Join("; ", bin.OriginalCategories)))));
        rows.Add(string.Join(",", Q("Summary"), Q("N=" + result.SampleSize), Q("Chi-square=" + N(result.ChiSquareStatistic)),
            Q("df=" + (result.DegreesOfFreedom?.ToString(CultureInfo.InvariantCulture) ?? "unavailable")),
            Q("critical=" + (result.CriticalValue is double cv ? N(cv) : "unavailable")),
            Q("p=" + (result.PValue is double p ? N(p) : "unavailable")), Q(result.Validity.ToString()),
            Q(result.Decision + " " + result.Method + " " + string.Join("; ", result.AssumptionsAndWarnings))));
        File.WriteAllLines(path, rows, new UTF8Encoding(true));
    }

    public void Export(string path, KolmogorovSmirnovTestResult result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(result);
        var rows = new List<string>
        {
            "Record,Index,Observation,Theoretical CDF,Empirical CDF below,Empirical CDF at,D+ contribution,D- contribution,D+ maximum,D- maximum,Sample size,Distribution,Parameters,Alpha,D+,D-,D,Critical value,P-value,Monte Carlo standard error,Reject null,Contains ties,Validity,Method,Bootstrap replications,Decision,Warnings"
        };

        foreach (KolmogorovSmirnovPointResult point in result.Points)
        {
            rows.Add(string.Join(",", Q("Observation"), N(point.ObservationIndex), N(point.SortedObservation),
                N(point.TheoreticalCdf), N(point.LowerEmpiricalCdf), N(point.UpperEmpiricalCdf),
                N(point.DPlusContribution), N(point.DMinusContribution),
                Q(IsMaximum(point.DPlusContribution, result.DPlus) ? "true" : "false"),
                Q(IsMaximum(point.DMinusContribution, result.DMinus) ? "true" : "false"),
                N(result.SampleSize), Q(result.Distribution.Type.ToString()), Q(DistributionParameters(result.Distribution)), N(result.SignificanceLevel),
                N(result.DPlus), N(result.DMinus), N(result.Statistic), N(result.CriticalValue), N(result.PValue),
                N(result.MonteCarloStandardError), Q(result.RejectNullHypothesis?.ToString()),
                Q(result.ContainsTies.ToString()), Q(result.Validity.ToString()), Q(result.Method),
                N(result.BootstrapReplications), Q(result.Decision), Q(string.Join("; ", result.AssumptionsAndWarnings))));
        }

        rows.Add(string.Join(",", Q("Summary"), string.Empty, string.Empty, string.Empty, string.Empty,
            string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, N(result.SampleSize),
            Q(result.Distribution.Type.ToString()), Q(DistributionParameters(result.Distribution)),
            N(result.SignificanceLevel), N(result.DPlus), N(result.DMinus),
            N(result.Statistic), N(result.CriticalValue), N(result.PValue), N(result.MonteCarloStandardError),
            Q(result.RejectNullHypothesis?.ToString()), Q(result.ContainsTies.ToString()),
            Q(result.Validity.ToString()), Q(result.Method), N(result.BootstrapReplications), Q(result.Decision),
            Q(string.Join("; ", result.AssumptionsAndWarnings))));
        File.WriteAllLines(path, rows, new UTF8Encoding(true));
    }

    private static string N(object? value) => value switch
    {
        null => string.Empty,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };
    private static bool IsMaximum(double contribution, double maximum) =>
        Math.Abs(contribution - maximum) <= Math.Max(1e-14, Math.Abs(maximum) * 1e-12);
    private static string DistributionParameters(GoodnessOfFitDistribution distribution) => distribution.Type switch
    {
        GoodnessOfFitDistributionType.Categorical => $"probabilities=[{string.Join(",", distribution.CategoryProbabilities!.Select(value => N(value)))}]",
        GoodnessOfFitDistributionType.Poisson => $"mean={N(distribution.PoissonMean)}",
        GoodnessOfFitDistributionType.Exponential => $"rate={N(distribution.Rate)}",
        GoodnessOfFitDistributionType.Uniform => $"minimum={N(distribution.Minimum)}; maximum={N(distribution.Maximum)}",
        GoodnessOfFitDistributionType.Normal or GoodnessOfFitDistributionType.PositiveTruncatedNormal =>
            $"mean={N(distribution.Mean)}; standard deviation={N(distribution.StandardDeviation)}",
        GoodnessOfFitDistributionType.Gamma => $"shape={N(distribution.Shape)}; scale={N(distribution.Scale)}",
        GoodnessOfFitDistributionType.Erlang => $"shape={N(distribution.ErlangShape)}; rate={N(distribution.Rate)}",
        _ => string.Empty
    };
    private static string Q(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
}
