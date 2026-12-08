using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class ResultsViewModel : ObservableObject
{
    private readonly ISimulationEngine _engine;
    private readonly CsvExportService _csv;
    private readonly SimulationRunStatus _runStatus;

    public ObservableCollection<ResultSummaryMetric> Summary { get; } = [];
    public ObservableCollection<CustomerResult> Customers { get; } = [];
    public ObservableCollection<ServerResult> Servers { get; } = [];
    public ObservableCollection<PriorityStatistics> Priorities { get; } = [];

    [ObservableProperty] private string _status = "No simulation has been initialized.";
    [ObservableProperty] private string _timeUnit = "simulation time units";
    [ObservableProperty] private bool _isPriorityRun;

    public ResultsViewModel(ISimulationEngine engine, CsvExportService csv, SimulationRunStatus? runStatus = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _runStatus = runStatus ?? new SimulationRunStatus();
        Refresh();
    }

    [RelayCommand]
    public void Refresh()
    {
        SimulationStatistics stats;
        SimulationConfiguration? configuration;
        SimulationState state;
        SimulationTerminationReason terminationReason;
        lock (_runStatus.SyncRoot)
        {
            stats = _engine.GetSnapshot();
            configuration = _engine.Configuration;
            state = _engine.State;
            terminationReason = _engine.TerminationReason;
        }
        Customers.Clear(); Servers.Clear(); Priorities.Clear(); Summary.Clear();
        foreach (CustomerResult customer in stats.CustomerResults) Customers.Add(customer);
        foreach (ServerResult server in stats.ServerResults) Servers.Add(server);
        foreach (PriorityStatistics item in stats.PriorityStatistics) Priorities.Add(item);
        IsPriorityRun = configuration?.Discipline == SchedulingDiscipline.PreemptivePriority;
        TimeUnit = configuration?.TimeUnitLabel ?? "simulation time units";
        Status = configuration is null
            ? "No simulation has been initialized."
            : state == SimulationState.Completed
                ? $"{HumanTermination(terminationReason)}; {stats.CompletedCustomers} of {stats.TotalArrivals} admitted customers completed. Time values: {TimeUnit}."
                : $"Partial snapshot at t={stats.TotalSimulationTime:F4} {TimeUnit}; unfinished result fields remain blank.";

        int waiting = stats.CustomerResults.Count(customer => customer.Status is CustomerStatus.Waiting or CustomerStatus.Preempted);
        int inService = stats.CustomerResults.Count(customer => customer.Status == CustomerStatus.InService);
        Add("Admitted customers", stats.TotalArrivals.ToString(), "All customers admitted into the system.");
        Add("Completed customers", stats.CompletedCustomers.ToString(), "Customers completed by the observation end.");
        Add("Waiting customers", waiting.ToString(), "Includes queued preempted customers.");
        Add("Customers in service", inService.ToString(), "Customers currently receiving service.");
        Add("Observation duration", F(stats.TotalSimulationTime), TimeUnit);
        Add("Mean waiting", F(stats.AverageWaitingTime), $"Completed-customer cohort; {TimeUnit}.");
        Add("Mean turnaround", F(stats.AverageTurnaroundTime), $"Completed-customer cohort; {TimeUnit}.");
        Add("Mean response", F(stats.AverageResponseTime), $"Completed customers that started service; {TimeUnit}.");
        Add("Mean service requirement", F(stats.AverageRequiredServiceDuration), $"All admitted customers; {TimeUnit}.");
        Add("Average queue length", F(stats.TimeWeightedAverageQueueLength), "Time-weighted; excludes customers in service.");
        Add("Average number in system", F(stats.TimeWeightedAverageNumberInSystem), "Time-weighted queue plus service.");
        Add("Throughput", F(stats.Throughput), $"Completed customers per {TimeUnit}.");
        Add("Overall utilization", F(stats.OverallCapacityUtilization), "Busy server capacity divided by configured capacity-time.");
        Add("Arrival-based initial waiting probability", F(stats.ProbabilityAnArrivalWaited), "Waited before first service; excludes later interruptions.");
        Add("Any waiting probability", F(stats.ProbabilityCustomerExperiencedAnyWaiting), "Includes interruption-related waiting.");
        Add("Empty-system time fraction", F(stats.ProbabilitySystemEmpty), "Fraction of observation time with no customers.");
        Add("All-servers-busy time fraction", F(stats.ProbabilityAllServersBusy), "Fraction of observation time every server was busy.");
    }

    [RelayCommand] private void ExportCustomers() => Export("Customer results", "customers.csv", path => _csv.ExportCustomers(path, Customers, TimeUnit));
    [RelayCommand] private void ExportServers() => Export("Server results", "servers.csv", path => _csv.ExportServers(path, Servers, TimeUnit));
    [RelayCommand] private void ExportPriorities() => Export("Priority results", "priorities.csv", path => _csv.ExportPriorities(path, Priorities, TimeUnit));
    [RelayCommand]
    private void ExportSummary()
    {
        SimulationStatistics snapshot;
        lock (_runStatus.SyncRoot) snapshot = _engine.GetSnapshot();
        Export("Simulation summary", "summary.csv", path => _csv.ExportSummary(path, snapshot, TimeUnit));
    }

    private void Add(string label, string value, string definition) => Summary.Add(new(label, value, definition));
    private static string F(double value) => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

    private static string HumanTermination(SimulationTerminationReason reason) => reason switch
    {
        SimulationTerminationReason.MaximumSimulationTimeReached => "Time limit reached",
        SimulationTerminationReason.MaximumCustomersCompleted => "Customer generation limit reached",
        SimulationTerminationReason.EventListExhausted => "Supplied events exhausted",
        _ => "Run completed"
    };

    private void Export(string title, string fileName, Action<string> write)
    {
        var dialog = new SaveFileDialog { Title = $"Export {title}", FileName = fileName, Filter = "CSV files (*.csv)|*.csv" };
        if (dialog.ShowDialog() != true) return;
        try { write(dialog.FileName); Status = $"Exported {title} to {dialog.FileName}."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Status = $"Export failed: {ex.Message}"; }
    }
}
