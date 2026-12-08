using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class SimulationSetupViewModel : ObservableObject
{
    private readonly ISimulationEngine _engine;
    private readonly IQueueingAnalysisService _analysis;
    private bool _updatingPreview;

    public IReadOnlyList<QueueingModelOption> AvailableModels { get; } =
    [
        new(QueueingModelType.MM1, "M/M/1"), new(QueueingModelType.MG1, "M/G/1"),
        new(QueueingModelType.GG1, "G/G/1"), new(QueueingModelType.MMC, "M/M/C"),
        new(QueueingModelType.MGC, "M/G/C"), new(QueueingModelType.GGC, "G/G/C")
    ];

    public IReadOnlyList<SchedulingDiscipline> AvailableDisciplines { get; } = Enum.GetValues<SchedulingDiscipline>();
    public IReadOnlyList<TimeUnitOption> TimeUnits { get; } = [new("Seconds", 1), new("Minutes", 60), new("Hours", 3600)];
    public IReadOnlyList<ManualExampleOption> ManualExamples { get; } =
    [
        new("Priority preemption reference", "Four-customer verified preemptive-resume case", 1, QueueingModelType.MM1,
            SchedulingDiscipline.PreemptivePriority,
            [new(1, 0, 8, 3), new(2, 2, 4, 2), new(3, 3, 2, 1), new(4, 4, 1, 1)]),
        new("Two-server parallel example", "Simultaneous arrivals served in parallel", 2, QueueingModelType.MMC,
            SchedulingDiscipline.FirstComeFirstServed,
            [new(1, 0, 4), new(2, 0, 3), new(3, 1, 2), new(4, 5, 1)])
    ];

    public DistributionEditorViewModel ArrivalDistributionEditor { get; } = new("Arrival distribution");
    public DistributionEditorViewModel ServiceDistributionEditor { get; } = new("Service distribution");
    public ObservableCollection<ManualCustomerInputRow> ManualCustomers { get; } = [];
    public bool ShowPriorityInputs => SelectedDiscipline == SchedulingDiscipline.PreemptivePriority;

    [ObservableProperty] private QueueingModelType _selectedModelType = QueueingModelType.MM1;
    [ObservableProperty] private int _serverCount = 1;
    [ObservableProperty] private SchedulingDiscipline _selectedDiscipline = SchedulingDiscipline.FirstComeFirstServed;
    [ObservableProperty] private TimeUnitOption _selectedTimeUnit = new("Minutes", 60);
    [ObservableProperty] private int _randomSeed = 42;
    [ObservableProperty] private bool _useTimeHorizon = true;
    [ObservableProperty] private double _maxSimulationTime = 100;
    [ObservableProperty] private bool _useMaxCustomers;
    [ObservableProperty] private int _maxCustomers = 1000;
    [ObservableProperty] private bool _firstArrivalAtTimeZero = true;
    [ObservableProperty] private bool _useManualDataset;
    [ObservableProperty] private ManualExampleOption? _selectedExample;
    [ObservableProperty] private ManualCustomerInputRow? _selectedManualCustomer;
    [ObservableProperty] private double _priority1Probability = 1d / 3;
    [ObservableProperty] private double _priority2Probability = 1d / 3;
    [ObservableProperty] private double _priority3Probability = 1d / 3;
    [ObservableProperty] private string _validationMessage = string.Empty;
    [ObservableProperty] private string _trafficIntensityText = "Traffic load: enter a valid configuration.";
    [ObservableProperty] private string _stabilityText = string.Empty;
    [ObservableProperty] private string _modelInstruction = string.Empty;
    [ObservableProperty] private bool _isConfigurationValid;

    public SimulationSetupViewModel(ISimulationEngine engine, IQueueingAnalysisService analysis)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
        ArrivalDistributionEditor.PropertyChanged += (_, _) => UpdatePreview();
        ServiceDistributionEditor.PropertyChanged += (_, _) => UpdatePreview();
        ManualCustomers.CollectionChanged += (_, _) => UpdatePreview();
        PropertyChanged += (_, _) => UpdatePreview();
        UpdateModelRules();
        UpdatePreview();
    }

    partial void OnSelectedModelTypeChanged(QueueingModelType value) => UpdateModelRules();
    partial void OnSelectedDisciplineChanged(SchedulingDiscipline value)
    {
        OnPropertyChanged(nameof(ShowPriorityInputs));
        UpdateModelRules();
    }
    partial void OnSelectedTimeUnitChanged(TimeUnitOption? oldValue, TimeUnitOption newValue)
    {
        if (oldValue is null) return;
        double factor = oldValue.SecondsPerUnit / newValue.SecondsPerUnit;
        ArrivalDistributionEditor.ConvertUnits(factor);
        ServiceDistributionEditor.ConvertUnits(factor);
        MaxSimulationTime *= factor;
        foreach (ManualCustomerInputRow row in ManualCustomers)
        {
            row.ArrivalTime *= factor;
            row.ServiceDuration *= factor;
        }
        UpdatePreview();
    }

    [RelayCommand]
    private void AddManualCustomer() => ManualCustomers.Add(new ManualCustomerInputRow(
        ManualCustomers.Count == 0 ? 1 : ManualCustomers.Max(row => row.Id) + 1,
        ManualCustomers.Count == 0 ? 0 : ManualCustomers.Max(row => row.ArrivalTime), 1,
        ShowPriorityInputs ? 3 : 0));

    [RelayCommand]
    private void RemoveManualCustomer()
    {
        if (SelectedManualCustomer is not null) ManualCustomers.Remove(SelectedManualCustomer);
    }

    [RelayCommand]
    private void LoadExample()
    {
        if (SelectedExample is null) return;
        SelectedModelType = SelectedExample.ModelType;
        SelectedDiscipline = SelectedExample.Discipline;
        ServerCount = SelectedExample.ServerCount;
        UseManualDataset = true;
        ManualCustomers.Clear();
        foreach (ManualCustomerRecord customer in SelectedExample.Customers)
            ManualCustomers.Add(new ManualCustomerInputRow(customer.Id, customer.ArrivalTime, customer.ServiceDuration, customer.Priority));
        ValidationMessage = $"Loaded example: {SelectedExample.Name}. This is explicit example input; it will not add stochastic arrivals.";
        UpdatePreview();
    }

    [RelayCommand]
    private void ImportManualCsv()
    {
        var dialog = new OpenFileDialog { Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*", Title = "Import manual customers" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            string[] lines = File.ReadLines(dialog.FileName).Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            var imported = new List<ManualCustomerInputRow>();
            int firstDataRow = lines.Length > 0 && !int.TryParse(lines[0].Split(',')[0].Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out _) ? 1 : 0;
            for (int lineIndex = firstDataRow; lineIndex < lines.Length; lineIndex++)
            {
                string[] fields = lines[lineIndex].Split(',');
                if (fields.Length < 3) throw new FormatException("Each row needs ID, arrival time, service duration, and optional priority.");
                imported.Add(new ManualCustomerInputRow(
                    int.Parse(fields[0], CultureInfo.InvariantCulture),
                    double.Parse(fields[1], CultureInfo.InvariantCulture),
                    double.Parse(fields[2], CultureInfo.InvariantCulture),
                    fields.Length > 3 ? int.Parse(fields[3], CultureInfo.InvariantCulture) : 0));
            }
            ManualCustomers.Clear();
            foreach (ManualCustomerInputRow row in imported) ManualCustomers.Add(row);
            UseManualDataset = true;
            ValidationMessage = $"Imported {ManualCustomers.Count} manual rows from {Path.GetFileName(dialog.FileName)}.";
            UpdatePreview();
        }
        catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or OverflowException)
        {
            ValidationMessage = $"CSV import failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ValidateConfiguration()
    {
        try
        {
            SimulationConfiguration config = BuildConfiguration();
            config.Validate();
            IsConfigurationValid = true;
            ValidationMessage = UseManualDataset
                ? $"Valid manual dataset: {ManualCustomers.Count} rows; simultaneous arrival order is preserved."
                : $"Valid {SelectedModelType} configuration with {ServerCount} server(s).";
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or FormatException or OverflowException)
        {
            IsConfigurationValid = false;
            ValidationMessage = ex.Message;
        }
        UpdatePreview();
    }

    [RelayCommand]
    private void InitializeSimulation()
    {
        ValidateConfiguration();
        if (!IsConfigurationValid) return;
        try
        {
            SimulationConfiguration configuration = BuildConfiguration();
            _engine.Initialize(configuration);
            ValidationMessage = UseManualDataset
                ? $"Initialized {ManualCustomers.Count} manual customers; no stochastic arrivals will be generated."
                : $"Initialized {SelectedModelType} with seed {RandomSeed} and {ServerCount} server(s).";
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            IsConfigurationValid = false;
            ValidationMessage = ex.Message;
        }
    }

    public SimulationConfiguration BuildConfiguration()
    {
        var priorityProbabilities = new Dictionary<int, double>
        {
            [1] = Priority1Probability, [2] = Priority2Probability, [3] = Priority3Probability
        };
        var config = new SimulationConfiguration
        {
            ModelType = SelectedModelType,
            ServerCount = ServerCount,
            Discipline = SelectedDiscipline,
            TimeUnitLabel = SelectedTimeUnit.Name,
            PriorityProbabilities = new System.Collections.ObjectModel.ReadOnlyDictionary<int, double>(priorityProbabilities),
            RandomSeed = RandomSeed,
            MaxSimulationTime = UseTimeHorizon ? MaxSimulationTime : null,
            MaxCustomers = UseMaxCustomers ? MaxCustomers : null,
            FirstArrivalAtTimeZero = FirstArrivalAtTimeZero,
            ManualCustomers = UseManualDataset
                ? new ManualCustomerDataset(ManualCustomers.Select(row => new ManualCustomerRecord(
                    row.Id, row.ArrivalTime, row.ServiceDuration, ShowPriorityInputs ? row.Priority : 0)))
                : null,
            ArrivalDistribution = ArrivalDistributionEditor.Build(),
            ServiceDistribution = ServiceDistributionEditor.Build()
        };
        config.Validate();
        return config;
    }

    private void UpdateModelRules()
    {
        bool generalArrival = SelectedModelType is QueueingModelType.GG1 or QueueingModelType.GGC;
        bool generalService = SelectedModelType is QueueingModelType.MG1 or QueueingModelType.MGC or QueueingModelType.GG1 or QueueingModelType.GGC;
        if (SelectedDiscipline == SchedulingDiscipline.PreemptivePriority)
        {
            generalArrival = false;
            generalService = false;
            ModelInstruction = "Preemptive-resume priority supports stochastic M/M/1. Manual priority examples may use supplied service times.";
        }
        else ModelInstruction = "Distribution options follow the selected Kendall model. All durations and rates use the selected time unit.";

        ArrivalDistributionEditor.SetAllowed(generalArrival
            ? ConcreteDistributions
            : [DistributionType.Exponential]);
        ServiceDistributionEditor.SetAllowed(generalService
            ? ConcreteDistributions
            : [DistributionType.Exponential]);
        UpdatePreview();
    }

    private static readonly DistributionType[] ConcreteDistributions =
    [DistributionType.Exponential, DistributionType.Deterministic, DistributionType.Uniform,
     DistributionType.Normal, DistributionType.Gamma, DistributionType.Erlang, DistributionType.Empirical];

    private void UpdatePreview()
    {
        if (_updatingPreview) return;
        _updatingPreview = true;
        try
        {
            SimulationConfiguration config = BuildConfiguration();
            if (UseManualDataset)
            {
                QueueingStabilityInfo load = config.GetStabilityInfo();
                TrafficIntensityText = $"Illustrative load from distribution fields: ρ = {load.TrafficIntensity:F4}. Manual customer data has no stochastic steady-state interpretation.";
                StabilityText = "Theory unavailable for finite manual datasets.";
            }
            else
            {
                QueueingAnalysisResult analysis = _analysis.Analyze(config);
                TrafficIntensityText = analysis.TrafficIntensity.Value is double rho
                    ? $"Offered load ρ = {rho:F4}"
                    : "Offered load is unavailable.";
                StabilityText = analysis.Stability switch
                {
                    QueueStabilityStatus.Stable => "Stable steady state",
                    QueueStabilityStatus.Critical => "Critical load; finite steady-state queue means do not exist",
                    QueueStabilityStatus.Overloaded => "Overloaded; no finite steady-state queue means",
                    _ => "Stability unavailable"
                };
            }
            IsConfigurationValid = true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or FormatException or OverflowException)
        {
            TrafficIntensityText = "Offered load: configuration needs attention.";
            StabilityText = string.Empty;
            IsConfigurationValid = false;
        }
        finally { _updatingPreview = false; }
    }
}

