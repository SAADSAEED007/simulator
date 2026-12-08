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
    private readonly INavigationService? _navigation;
    private SimulationStatistics _snapshot = new();

    public ObservableCollection<ResultSummaryMetric> Summary { get; } = [];
    public ObservableCollection<CustomerResult> Customers { get; } = [];
    public ObservableCollection<ServerResult> Servers { get; } = [];
    public ObservableCollection<PriorityStatistics> Priorities { get; } = [];

    [ObservableProperty] private string _status = "No simulation has been prepared.";
    [ObservableProperty] private string _timeUnit = "simulation time units";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCustomersCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportServersCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportSummaryCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPrioritiesCommand))]
    private bool _hasConfiguration;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportPrioritiesCommand))]
    private bool _isPriorityRun;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCustomersCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportServersCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportSummaryCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPrioritiesCommand))]
    private bool _hasObservations;
    [ObservableProperty] private string _runStatusLabel = "No results";
    [ObservableProperty] private string _runConfigurationSummary = "No active run configuration.";
    [ObservableProperty] private string _observationSummary = "Configure a simulation to begin.";
    [ObservableProperty] private string _waitingDisplay = "—";
    [ObservableProperty] private string _turnaroundDisplay = "—";
    [ObservableProperty] private string _queueDisplay = "—";
    [ObservableProperty] private string _utilizationDisplay = "—";
    [ObservableProperty] private string _emptyStateMessage = "No simulation results are available yet.";

    public bool CanExportResults => HasConfiguration && HasObservations;
    public bool CanExportPriorities => CanExportResults && IsPriorityRun;
    public bool ShowEmptyState => !HasObservations;
    public bool ShowSetupEmptyAction => !HasConfiguration;

    partial void OnHasConfigurationChanged(bool value) => OnPropertyChanged(nameof(ShowSetupEmptyAction));
    partial void OnHasObservationsChanged(bool value) => OnPropertyChanged(nameof(ShowEmptyState));

    public ResultsViewModel(ISimulationEngine engine, CsvExportService csv, SimulationRunStatus? runStatus = null,
        INavigationService? navigation = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _runStatus = runStatus ?? new SimulationRunStatus();
        _navigation = navigation;
        Refresh();
    }

    [RelayCommand]
    public void Refresh()
    {
        SimulationStatistics stats;
        SimulationConfiguration? configuration;
        SimulationState state;
        SimulationTerminationReason terminationReason;
        bool runActive;
        bool runPaused;
        bool wasStopped;
        lock (_runStatus.SyncRoot)
        {
            stats = _engine.GetSnapshot();
            configuration = _engine.Configuration;
            state = _engine.State;
            terminationReason = _engine.TerminationReason;
            runActive = _runStatus.IsActive;
            runPaused = _runStatus.IsPaused;
            wasStopped = _runStatus.WasStopped;
        }
        _snapshot = stats;
        Customers.Clear(); Servers.Clear(); Priorities.Clear(); Summary.Clear();
        foreach (CustomerResult customer in stats.CustomerResults) Customers.Add(customer);
        foreach (ServerResult server in stats.ServerResults) Servers.Add(server);
        foreach (PriorityStatistics item in stats.PriorityStatistics) Priorities.Add(item);
        IsPriorityRun = configuration?.Discipline == SchedulingDiscipline.PreemptivePriority;
        TimeUnit = configuration?.TimeUnitLabel ?? "simulation time units";
        HasConfiguration = configuration is not null;
        HasObservations = configuration is not null &&
            (stats.TotalArrivals > 0 || stats.TotalSimulationTime > 0 || stats.CompletedCustomers > 0);
        RunConfigurationSummary = configuration is null ? "No active run configuration." : FormatConfiguration(configuration);
        RunStatusLabel = DescribeRunStatus(configuration, state, terminationReason, runActive, runPaused, wasStopped, HasObservations);
        Status = DescribeStatus(configuration, RunStatusLabel, HasObservations);
        ObservationSummary = configuration is null
            ? "Configure a simulation to view its observed results."
            : $"Observed {F(stats.TotalSimulationTime)} {TimeUnit} · {stats.TotalArrivals} admitted · {stats.CompletedCustomers} completed · {Math.Max(0, stats.TotalArrivals - stats.CompletedCustomers)} unfinished";
        EmptyStateMessage = configuration is null
            ? "Prepare a simulation to see customer, server, and performance results."
            : "No customer events have been observed yet. Run or step the simulation to populate results.";

        WaitingDisplay = stats.CompletedCustomers > 0 ? F(stats.AverageWaitingTime) : "—";
        TurnaroundDisplay = stats.CompletedCustomers > 0 ? F(stats.AverageTurnaroundTime) : "—";
        QueueDisplay = stats.TotalSimulationTime > 0 ? F(stats.TimeWeightedAverageQueueLength) : "—";
        UtilizationDisplay = stats.TotalSimulationTime > 0 ? stats.OverallCapacityUtilization.ToString("P2") : "—";

        if (configuration is null) return;

        int waiting = stats.CustomerResults.Count(customer => customer.Status is CustomerStatus.Waiting or CustomerStatus.Preempted);
        int inService = stats.CustomerResults.Count(customer => customer.Status == CustomerStatus.InService);
        Add("Waiting customers", waiting.ToString(), "Currently queued, including customers waiting after preemption.");
        Add("Customers in service", inService.ToString(), "Currently receiving service at the observation end.");
        Add("Mean response", Available(stats.CompletedCustomers > 0, stats.AverageResponseTime), $"Completed customers only; {TimeUnit}. Response is first service start minus arrival.");
        Add("Mean service requirement", Available(stats.TotalArrivals > 0, stats.AverageRequiredServiceDuration), $"All admitted customers, including unfinished; {TimeUnit}.");
        Add("Mean interarrival", Available(stats.TotalArrivals > 1, stats.AverageInterarrivalTime), $"Adjacent admitted arrivals; {TimeUnit}. The first arrival has no interarrival interval.");
        Add("Average number in system", Available(stats.TotalSimulationTime > 0, stats.TimeWeightedAverageNumberInSystem), "Time-weighted queue plus customers in service.");
        Add("Throughput", Available(stats.TotalSimulationTime > 0, stats.Throughput), $"Completed customers per {TimeUnit}.");
        Add("Initial waiting probability", Percent(stats.TotalArrivals > 0, stats.ProbabilityAnArrivalWaited), "Arrival-based share waiting before first service; later interruptions are excluded.");
        Add("Any waiting probability", Percent(stats.TotalArrivals > 0, stats.ProbabilityCustomerExperiencedAnyWaiting), "Arrival-based share experiencing any total waiting, including post-preemption delays.");
        Add("Empty-system time fraction", Percent(stats.TotalSimulationTime > 0, stats.ProbabilitySystemEmpty), "Percent of observation time with no customers.");
        Add("All-servers-busy time fraction", Percent(stats.TotalSimulationTime > 0, stats.ProbabilityAllServersBusy), "Percent of observation time when every configured server was busy.");
        Add("Observed busy server time", Available(stats.TotalSimulationTime > 0, stats.ObservedBusyTime), $"Sum over configured servers; {TimeUnit}.");
        Add("Observed idle server time", Available(stats.TotalSimulationTime > 0, stats.ObservedIdleTime), $"Sum over configured servers; {TimeUnit}.");
        Add("Maximum observed queue", stats.TotalArrivals > 0 ? stats.MaxObservedQueueLength.ToString() : "—", "Largest number waiting at an observed event.");
        Add("Preemptions", stats.TotalArrivals > 0 ? stats.PreemptionCount.ToString() : "—", "Service interruptions under the configured priority discipline.");
    }

    [RelayCommand(CanExecute = nameof(CanExportResultsCommandEnabled))]
    private void ExportCustomers() => Export("Customer results", "customers.csv", path => _csv.ExportCustomers(path, Customers, TimeUnit));
    [RelayCommand(CanExecute = nameof(CanExportResultsCommandEnabled))]
    private void ExportServers() => Export("Server results", "servers.csv", path => _csv.ExportServers(path, Servers, TimeUnit));
    [RelayCommand(CanExecute = nameof(CanExportPrioritiesCommandEnabled))]
    private void ExportPriorities() => Export("Priority results", "priorities.csv", path => _csv.ExportPriorities(path, Priorities, TimeUnit));
    [RelayCommand(CanExecute = nameof(CanExportResultsCommandEnabled))]
    private void ExportSummary()
    {
        Export("Simulation summary", "summary.csv", path => _csv.ExportSummary(path, _snapshot, TimeUnit));
    }

    [RelayCommand]
    private void NavigateToSetup() => _navigation?.NavigateTo<SimulationSetupViewModel>();

    [RelayCommand]
    private void NavigateToDashboard() => _navigation?.NavigateTo<DashboardViewModel>();

    private bool CanExportResultsCommandEnabled() => CanExportResults;
    private bool CanExportPrioritiesCommandEnabled() => CanExportPriorities;

    private void Add(string label, string value, string definition) => Summary.Add(new(label, value, definition));
    private static string F(double value) => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

    private static string Available(bool isAvailable, double value) => isAvailable ? F(value) : "—";
    private static string Percent(bool isAvailable, double value) => isAvailable ? value.ToString("P2", System.Globalization.CultureInfo.InvariantCulture) : "—";

    private static string FormatConfiguration(SimulationConfiguration configuration)
    {
        string context = configuration.ManualCustomers is not null
            ? $"Manual dataset · {configuration.ManualCustomers.Customers.Count} supplied customers"
            : configuration.ModelType switch
            {
                QueueingModelType.MM1 => "M/M/1",
                QueueingModelType.MG1 => "M/G/1",
                QueueingModelType.GG1 => "G/G/1",
                QueueingModelType.MMC => "M/M/C",
                QueueingModelType.MGC => "M/G/C",
                QueueingModelType.GGC => "G/G/C",
                _ => "Queueing simulation"
            };
        string discipline = configuration.Discipline == SchedulingDiscipline.PreemptivePriority
            ? "Preemptive resume priority" : "FCFS";
        string servers = configuration.ServerCount == 1 ? "1 server" : $"{configuration.ServerCount} servers";
        return $"{context} · {discipline} · {servers} · {configuration.TimeUnitLabel}";
    }

    private static string DescribeRunStatus(SimulationConfiguration? configuration, SimulationState state,
        SimulationTerminationReason reason, bool runActive, bool runPaused, bool wasStopped, bool hasObservations)
    {
        if (configuration is null) return "No results";
        if (state == SimulationState.Completed)
            return reason switch
            {
                SimulationTerminationReason.MaximumSimulationTimeReached => "Time horizon reached",
                SimulationTerminationReason.MaximumCustomersCompleted => "Customer limit reached",
                SimulationTerminationReason.EventListExhausted => "Supplied events exhausted",
                _ => "Completed"
            };
        if (runActive && runPaused) return "Paused snapshot";
        if (runActive) return "Running snapshot";
        if (wasStopped && state == SimulationState.Running) return "Stopped with partial results";
        if (!hasObservations) return "Ready · no observations";
        return "Observation snapshot · ready to continue";
    }

    private static string DescribeStatus(SimulationConfiguration? configuration, string runStatus, bool hasObservations)
    {
        if (configuration is null) return "No simulation has been prepared. Configure a run to view results.";
        if (!hasObservations) return $"{runStatus}. No customer events have been observed yet.";
        return runStatus switch
        {
            "Running snapshot" => "The simulation is running. Values below come from a consistent observation snapshot.",
            "Paused snapshot" => "The simulation is paused. Values below reflect the paused observation snapshot.",
            "Stopped with partial results" => "The simulation was stopped by the user. Partial results are retained.",
            "Time horizon reached" => "The configured observation horizon was reached; unfinished customers remain unfinished.",
            "Customer limit reached" => "The configured customer generation limit was reached.",
            "Supplied events exhausted" => "All supplied customer events have been exhausted.",
            _ => "The simulation run completed."
        };
    }

    private void Export(string title, string fileName, Action<string> write)
    {
        var dialog = new SaveFileDialog { Title = $"Export {title}", FileName = fileName, Filter = "CSV files (*.csv)|*.csv" };
        if (dialog.ShowDialog() != true) return;
        try { write(dialog.FileName); Status = $"Exported {title} to {dialog.FileName}."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Status = $"Export failed: {ex.Message}"; }
    }
}
