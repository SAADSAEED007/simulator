using System.Globalization;
using System.IO;
using System.Text;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.Services;

public sealed class CsvExportService
{
    public void ExportCustomers(string path, IEnumerable<CustomerResult> customers, string timeUnit)
    {
        var rows = new List<string>
        {
            Header($"CustomerId,Interarrival ({timeUnit}),Arrival ({timeUnit}),Required service ({timeUnit}),Remaining service ({timeUnit}),Server,First start ({timeUnit}),Departure ({timeUnit}),Total waiting ({timeUnit}),Turnaround ({timeUnit}),Response ({timeUnit}),Status,Priority,Preemptions")
        };
        rows.AddRange(customers.Select(customer => string.Join(",",
            N(customer.Id), N(customer.InterarrivalTime), N(customer.ArrivalTime), N(customer.RequiredServiceDuration),
            N(customer.RemainingServiceTime), N(customer.AssignedServerId), N(customer.FirstServiceStartTime),
            N(customer.DepartureTime), N(customer.WaitingTime), N(customer.TurnaroundTime), N(customer.ResponseTime),
            Q(customer.Status.ToString()), N(customer.Priority), N(customer.PreemptionCount))));
        Write(path, rows);
    }

    public void ExportServers(string path, IEnumerable<ServerResult> servers, string timeUnit)
    {
        var rows = new List<string> { Header($"ServerId,Completed customers,Busy time ({timeUnit}),Idle time ({timeUnit}),Utilization,Busy at observation end") };
        rows.AddRange(servers.Select(server => string.Join(",", N(server.ServerId), N(server.CompletedCustomers),
            N(server.BusyTime), N(server.IdleTime), N(server.Utilization), N(server.IsBusyAtObservationEnd))));
        Write(path, rows);
    }

    public void ExportPriorities(string path, IEnumerable<PriorityStatistics> priorities, string timeUnit)
    {
        var rows = new List<string> { Header($"Priority,Admitted,Completed,Unfinished,Mean total waiting ({timeUnit}),Mean response ({timeUnit}),Mean turnaround ({timeUnit}),Mean service requirement ({timeUnit}),Preemptions") };
        rows.AddRange(priorities.Select(item => string.Join(",", N(item.Priority), N(item.AdmittedCustomers),
            N(item.CompletedCustomers), N(item.UnfinishedCustomers), N(item.AverageWaitingTime),
            N(item.AverageResponseTime), N(item.AverageTurnaroundTime), N(item.AverageRequiredServiceDuration), N(item.TotalPreemptions))));
        Write(path, rows);
    }

    public void ExportSummary(string path, SimulationStatistics statistics, string timeUnit)
    {
        string[][] values =
        [
            ["Metric", "Value", "Definition"],
            ["Admitted customers", N(statistics.TotalArrivals), "All admitted arrivals"],
            ["Completed customers", N(statistics.CompletedCustomers), "Customers completed by observation end"],
            ["Observation duration", N(statistics.TotalSimulationTime), timeUnit],
            ["Mean completed-customer waiting", N(statistics.AverageWaitingTime), timeUnit],
            ["Mean completed-customer turnaround", N(statistics.AverageTurnaroundTime), timeUnit],
            ["Mean completed-customer response", N(statistics.AverageResponseTime), timeUnit],
            ["Mean admitted service requirement", N(statistics.AverageRequiredServiceDuration), timeUnit],
            ["Time-weighted average queue", N(statistics.TimeWeightedAverageQueueLength), "Waiting customers"],
            ["Time-weighted number in system", N(statistics.TimeWeightedAverageNumberInSystem), "Customers"],
            ["Throughput", N(statistics.Throughput), $"Customers per {timeUnit}"],
            ["Overall capacity utilization", N(statistics.OverallCapacityUtilization), "Fraction of configured server capacity"],
            ["Initial arrival waiting probability", N(statistics.ProbabilityAnArrivalWaited), "Wait before first service"],
            ["Any waiting probability", N(statistics.ProbabilityCustomerExperiencedAnyWaiting), "Includes interruption-related waiting"],
            ["Empty-system time fraction", N(statistics.ProbabilitySystemEmpty), "Observation-time fraction"],
            ["All-servers-busy time fraction", N(statistics.ProbabilityAllServersBusy), "Observation-time fraction"]
        ];
        Write(path, values.Select(row => string.Join(",", row.Select(Q))));
    }

    private static void Write(string path, IEnumerable<string> lines) => File.WriteAllLines(path, lines, new UTF8Encoding(true));
    private static string Header(string value) => value;
    private static string N(object? value) => value switch
    {
        null => string.Empty,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };
    private static string Q(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
}
