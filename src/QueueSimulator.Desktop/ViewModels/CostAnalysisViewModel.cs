using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Microsoft.Win32;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class CostAnalysisViewModel : ObservableObject
{
    private readonly IQueueingCostAnalysisService _costAnalysis;
    private readonly ISimulationEngine _engine;
    private readonly QueueCostCsvExportService _csv;
    private readonly SimulationRunStatus _runStatus;
    private TimeUnitOption _previousTimeUnit;

    public SimulationSetupViewModel Setup { get; }
    public IReadOnlyList<QueueCostModeOption> CostModes { get; } =
    [
        new(QueueCostMode.QueueWaiting, "Queue waiting cost (Cw × Lq)"),
        new(QueueCostMode.TimeInSystem, "Time-in-system cost (Ct × L)")
    ];
    public ObservableCollection<QueueCostCandidateResult> CandidateResults { get; } = [];
    public ObservableCollection<QueueCostAlternativeInputViewModel> Alternatives { get; } = [];
    public ObservableCollection<QueueCostAlternativeResult> AlternativeResults { get; } = [];

    [ObservableProperty] private QueueCostModeOption _selectedCostMode =
        new(QueueCostMode.QueueWaiting, "Queue waiting cost (Cw × Lq)");
    [ObservableProperty] private double _serverOperatingCost = 250;
    [ObservableProperty] private double _queueWaitingCost = 1000;
    [ObservableProperty] private double _timeInSystemCost;
    [ObservableProperty] private string _currencyLabel = "CU";
    [ObservableProperty] private int _minimumServerCount = 1;
    [ObservableProperty] private int _maximumServerCount = 5;
    [ObservableProperty] private string _unitLabel = "Hours";
    [ObservableProperty] private QueueCostOptimizationResult? _optimization;
    [ObservableProperty] private ObservedQueueCostResult? _observedCost;
    [ObservableProperty] private string _statusMessage = "Configure a queue, cost basis, and candidate range, then calculate.";
    [ObservableProperty] private string _recommendation = "No candidate comparison has been calculated.";
    [ObservableProperty] private string _scopeDescription = string.Empty;
    [ObservableProperty] private ISeries[] _costSeries = [];
    [ObservableProperty] private Axis[] _costXAxes = [new Axis { Name = "Server count" }];
    [ObservableProperty] private Axis[] _costYAxes = [new Axis { Name = "Cost rate" }];

    public CostAnalysisViewModel(SimulationSetupViewModel setup,
        IQueueingCostAnalysisService costAnalysis, ISimulationEngine engine,
        QueueCostCsvExportService csv, SimulationRunStatus? runStatus = null)
    {
        Setup = setup ?? throw new ArgumentNullException(nameof(setup));
        _costAnalysis = costAnalysis ?? throw new ArgumentNullException(nameof(costAnalysis));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _runStatus = runStatus ?? new SimulationRunStatus();

        Setup.SelectedModelType = QueueingModelType.MMC;
        Setup.ServerCount = 1;
        _previousTimeUnit = Setup.SelectedTimeUnit;
        Setup.SelectedTimeUnit = Setup.TimeUnits.Single(unit => unit.Name == "Hours");
        UnitLabel = Setup.SelectedTimeUnit.Name;
        Setup.ArrivalDistributionEditor.Rate = 8;
        Setup.ServiceDistributionEditor.Rate = 10;
        Setup.PropertyChanged += OnSetupPropertyChanged;
    }

    partial void OnSelectedCostModeChanged(QueueCostModeOption value)
    {
        if (value is null) return;
        OnPropertyChanged(nameof(SelectedCustomerCostLabel));
    }

    public string SelectedCustomerCostLabel => SelectedCostMode.Mode == QueueCostMode.QueueWaiting
        ? $"Waiting customer cost per customer-hour ({CurrencyLabel}/{UnitLabel})"
        : $"Time-in-system cost per customer-hour ({CurrencyLabel}/{UnitLabel})";

    [RelayCommand]
    private void Calculate()
    {
        try
        {
            // A theoretical recalculation may change the queue or cost basis. Do not
            // continue displaying/exporting an observed result produced from the
            // previous run and inputs.
            ObservedCost = null;
            ValidateCandidateRange();
            Setup.ServerCount = 1; // The base configuration is a template; each candidate receives its own C.
            SimulationConfiguration configuration = Setup.BuildConfiguration();
            if (configuration.ManualCustomers is not null)
                throw new ArgumentException("Cost optimization needs a stochastic queue configuration; manual rows do not define steady-state costs.");

            QueueCostParameters costs = BuildCosts();
            int[] counts = Enumerable.Range(MinimumServerCount, checked(MaximumServerCount - MinimumServerCount + 1)).ToArray();
            Optimization = _costAnalysis.Optimize(new QueueCostOptimizationRequest(configuration, counts, costs));
            CandidateResults.Clear();
            foreach (QueueCostCandidateResult item in Optimization.Candidates) CandidateResults.Add(item);

            AlternativeResults.Clear();
            QueueCostAlternative[] alternatives = Alternatives.Select(input => BuildAlternative(input, configuration)).ToArray();
            foreach (QueueCostAlternativeResult item in _costAnalysis.CompareAlternatives(alternatives, costs))
                AlternativeResults.Add(item);

            Recommendation = Optimization.Summary;
            ScopeDescription = Optimization.SearchScope;
            StatusMessage = $"Calculated {CandidateResults.Count} server-count candidates and {AlternativeResults.Count} equipment alternatives. Costs are in {CurrencyLabel}/{UnitLabel}; no currency conversion is performed.";
            RefreshGraph();
            OnPropertyChanged(nameof(SelectedCustomerCostLabel));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException or OverflowException)
        {
            Optimization = null;
            CandidateResults.Clear();
            AlternativeResults.Clear();
            CostSeries = [];
            Recommendation = "No recommendation is available for the current inputs.";
            ScopeDescription = string.Empty;
            StatusMessage = ex.Message;
        }
    }

    [RelayCommand]
    private void AddAlternative()
    {
        var editor = new DistributionEditorViewModel("Alternative service distribution");
        editor.SetFrom(Setup.ServiceDistributionEditor.Build());
        Alternatives.Add(new QueueCostAlternativeInputViewModel(editor)
        {
            Name = $"Alternative {Alternatives.Count + 1}",
            TotalOperatingCostPerTimeUnit = 500
        });
    }

    [RelayCommand]
    private void RemoveAlternative(QueueCostAlternativeInputViewModel? alternative)
    {
        if (alternative is not null) Alternatives.Remove(alternative);
    }

    [RelayCommand]
    private void CalculateObservedCost()
    {
        try
        {
            SimulationStatistics snapshot;
            SimulationConfiguration configuration;
            lock (_runStatus.SyncRoot)
            {
                configuration = _engine.Configuration ??
                    throw new InvalidOperationException("Initialize and run a simulation before calculating observed cost.");
                snapshot = _engine.GetSnapshot();
            }
            if (!string.Equals(configuration.TimeUnitLabel, UnitLabel, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"The current run uses {configuration.TimeUnitLabel}, while the cost inputs use {UnitLabel}. Configure matching units before comparing.");

            ObservedCost = _costAnalysis.CalculateObservedCost(snapshot, configuration.ServerCount, BuildCosts());
            StatusMessage = $"Observed cost over H={ObservedCost.ObservationDuration:G} {UnitLabel}: " +
                $"operating {ObservedCost.ObservedOperatingCost:G8}, customer delay {ObservedCost.ApplicableCustomerCost:G8}, " +
                $"total {ObservedCost.TotalAccumulatedCost:G8} {CurrencyLabel}.";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            ObservedCost = null;
            StatusMessage = ex.Message;
        }
    }

    [RelayCommand]
    private void ExportCsv()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export queue cost analysis",
            FileName = "queue-cost-analysis.csv",
            Filter = "CSV files (*.csv)|*.csv"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _csv.Export(dialog.FileName, Optimization, AlternativeResults, ObservedCost);
            StatusMessage = $"Exported cost analysis to {dialog.FileName}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusMessage = $"CSV export failed: {ex.Message}";
        }
    }

    private QueueCostAlternative BuildAlternative(QueueCostAlternativeInputViewModel input,
        SimulationConfiguration baseConfiguration)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
            throw new ArgumentException("Every equipment alternative needs a name.");
        if (input.ServerCount < 1)
            throw new ArgumentException($"Alternative '{input.Name}' must have at least one server.");
        var configuration = CopyConfiguration(baseConfiguration, input.ModelType,
            input.ServerCount, input.ServiceDistribution.Build());
        return new QueueCostAlternative(input.Name, configuration, 0,
            input.TotalOperatingCostPerTimeUnit);
    }

    private QueueCostParameters BuildCosts() => new(
        SelectedCostMode.Mode, ServerOperatingCost, QueueWaitingCost, TimeInSystemCost,
        CurrencyLabel, UnitLabel);

    private void ValidateCandidateRange()
    {
        if (MinimumServerCount < 1 || MaximumServerCount < MinimumServerCount)
            throw new ArgumentException("Candidate server counts must satisfy 1 ≤ minimum ≤ maximum.");
        if (MaximumServerCount > 1000)
            throw new ArgumentException("The maximum candidate count is limited to 1000 for a practical bounded comparison.");
        if ((Setup.SelectedModelType is QueueingModelType.MM1 or QueueingModelType.MG1 or QueueingModelType.GG1) &&
            (MinimumServerCount != 1 || MaximumServerCount != 1))
            throw new ArgumentException($"{Setup.SelectedModelType} is a single-server model; set both candidate bounds to 1.");
    }

    private void RefreshGraph()
    {
        if (Optimization is null || CandidateResults.Count == 0)
        {
            CostSeries = [];
            return;
        }
        CostXAxes = [new Axis
        {
            Name = "Server count",
            Labels = CandidateResults.Select(row => $"C={row.ServerCount}").ToArray()
        }];
        CostYAxes = [new Axis { Name = $"Cost per {UnitLabel} ({CurrencyLabel}/{UnitLabel})", MinLimit = 0 }];
        CostSeries =
        [
            new ColumnSeries<double>
            {
                Name = "Server operating cost rate",
                Values = CandidateResults.Select(row => row.OperatingCostRate).ToArray()
            },
            new ColumnSeries<double>
            {
                Name = SelectedCostMode.Mode == QueueCostMode.QueueWaiting
                    ? "Customer queue-waiting cost rate"
                    : "Customer time-in-system cost rate",
                Values = CandidateResults.Select(row => row.CustomerDelayCostRate ?? double.NaN).ToArray()
            }
        ];
    }

    private static SimulationConfiguration CopyConfiguration(SimulationConfiguration source,
        QueueingModelType model, int serverCount, DistributionConfiguration service) => new()
    {
        ModelType = model,
        ServerCount = serverCount,
        Discipline = source.Discipline,
        TimeUnitLabel = source.TimeUnitLabel,
        PriorityProbabilities = source.PriorityProbabilities,
        RandomSeed = source.RandomSeed,
        MaxSimulationTime = source.MaxSimulationTime,
        MaxCustomers = source.MaxCustomers,
        FirstArrivalAtTimeZero = source.FirstArrivalAtTimeZero,
        ArrivalDistribution = source.ArrivalDistribution,
        ServiceDistribution = service
    };

    private void OnSetupPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Setup.SelectedTimeUnit)) return;
        TimeUnitOption current = Setup.SelectedTimeUnit;
        double costConversion = current.SecondsPerUnit / _previousTimeUnit.SecondsPerUnit;
        ServerOperatingCost *= costConversion;
        QueueWaitingCost *= costConversion;
        TimeInSystemCost *= costConversion;
        foreach (QueueCostAlternativeInputViewModel item in Alternatives)
        {
            item.TotalOperatingCostPerTimeUnit *= costConversion;
            item.ServiceDistribution.ConvertUnits(_previousTimeUnit.SecondsPerUnit / current.SecondsPerUnit);
        }
        _previousTimeUnit = current;
        UnitLabel = current.Name;
        ObservedCost = null;
        Optimization = null;
        CandidateResults.Clear();
        AlternativeResults.Clear();
        CostSeries = [];
        OnPropertyChanged(nameof(SelectedCustomerCostLabel));
    }
}
