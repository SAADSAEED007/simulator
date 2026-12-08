using System.Globalization;
using System.IO;
using System.Text;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.Services;

public sealed class QueueCostCsvExportService
{
    public void Export(string path, QueueCostOptimizationResult? optimization,
        IEnumerable<QueueCostAlternativeResult> alternatives, ObservedQueueCostResult? observed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(alternatives);
        var lines = new List<string>
        {
            "Record,Name,Servers,Stability,Offered traffic intensity,Mean Wq,Mean W,Mean Lq,Mean L,Operating cost rate,Customer delay cost rate,Total cost rate,Classification,Method,Warnings,Currency,Time unit,Observation duration,Queue area,System area,Observed operating cost,Observed queue-waiting cost,Observed time-in-system cost,Applicable customer cost,Total accumulated cost,Average total cost rate"
        };
        if (optimization is not null)
        {
            foreach (QueueCostCandidateResult item in optimization.Candidates)
                lines.Add(string.Join(",", Q("Candidate"), Q($"C={item.ServerCount}"), N(item.ServerCount),
                    Q(item.Stability.ToString()), N(item.OfferedTrafficIntensity), N(item.MeanWaitingTime),
                    N(item.MeanTimeInSystem), N(item.MeanQueueLength), N(item.MeanNumberInSystem),
                    N(item.OperatingCostRate), N(item.CustomerDelayCostRate), N(item.TotalCostRate),
                    Q(item.Classification.ToString()), Q(item.MethodName), Q(string.Join("; ", item.Warnings)),
                    Q(optimization.Costs.CurrencyLabel), Q(optimization.Costs.TimeUnitLabel),
                    string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                    string.Empty, string.Empty, string.Empty));
        }
        foreach (QueueCostAlternativeResult item in alternatives)
            lines.Add(string.Join(",", Q("Alternative"), Q(item.Name), N(item.ServerCount),
                Q(item.Stability.ToString()), N(item.OfferedTrafficIntensity), N(item.MeanWaitingTime),
                N(item.MeanTimeInSystem), N(item.MeanQueueLength), N(item.MeanNumberInSystem),
                N(item.OperatingCostRate), N(item.CustomerDelayCostRate), N(item.TotalCostRate),
                Q(item.Classification.ToString()), Q(item.MethodName), Q(string.Join("; ", item.Warnings)),
                Q(optimization?.Costs.CurrencyLabel ?? observed?.CurrencyLabel ?? string.Empty),
                Q(optimization?.Costs.TimeUnitLabel ?? observed?.TimeUnitLabel ?? string.Empty),
                string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                string.Empty, string.Empty, string.Empty));

        if (observed is not null)
        {
            lines.Add(string.Join(",", Q("Observed"), Q("Finite simulation interval"), string.Empty,
                string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                string.Empty, string.Empty, string.Empty, Q("Observed"), Q("Finite-horizon DES"),
                Q("Accumulated costs; customer cost follows the selected mode."), Q(observed.CurrencyLabel),
                Q(observed.TimeUnitLabel), N(observed.ObservationDuration), N(observed.QueueArea),
                N(observed.SystemArea), N(observed.ObservedOperatingCost), N(observed.ObservedQueueWaitingCost),
                N(observed.ObservedTimeInSystemCost), N(observed.ApplicableCustomerCost),
                N(observed.TotalAccumulatedCost), N(observed.AverageTotalCostRate)));
        }

        File.WriteAllLines(path, lines, new UTF8Encoding(true));
    }

    private static string N(object? value) => value switch
    {
        null => string.Empty,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static string Q(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
}
