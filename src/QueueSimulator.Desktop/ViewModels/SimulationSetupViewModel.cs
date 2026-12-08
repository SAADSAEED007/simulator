using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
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

public sealed partial class SimulationSetupViewModel : ObservableObject
{
    private readonly ISimulationEngine _engine;
    private readonly IQueueingAnalysisService _analysis;
    private bool _updatingPreview;
    private bool _updatingModelRules;
    private bool _timeLimitTouched;
    private bool _changingModeTimeHorizon;
    private bool _timeHorizonBeforeManual = true;
    private readonly INavigationService? _navigation;
    private readonly SimulationRunStatus? _runStatus;
    private readonly Func<string, bool>? _confirmReplacement;
    private readonly HashSet<ManualCustomerInputRow> _observedManualRows = [];

    public IReadOnlyList<QueueingModelOption> AvailableModels { get; } =
    [
        new(QueueingModelType.MM1, "M/M/1"), new(QueueingModelType.MG1, "M/G/1"),
        new(QueueingModelType.GG1, "G/G/1"), new(QueueingModelType.MMC, "M/M/C"),
        new(QueueingModelType.MGC, "M/G/C"), new(QueueingModelType.GGC, "G/G/C")
    ];

    public IReadOnlyList<SchedulingDiscipline> AvailableDisciplines { get; } = Enum.GetValues<SchedulingDiscipline>();
    public IReadOnlyList<SchedulingOption> SchedulingOptions { get; } =
    [new(SchedulingDiscipline.FirstComeFirstServed, "First come, first served (FCFS)"),
     new(SchedulingDiscipline.PreemptivePriority, "Preemptive priority")];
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

    public DistributionEditorViewModel ArrivalDistributionEditor { get; } = new("Arrival distribution", .1, isArrivalDistribution: true);
    public DistributionEditorViewModel ServiceDistributionEditor { get; } = new("Service distribution", .125);
    public ObservableCollection<ManualCustomerInputRow> ManualCustomers { get; } = [];
    public bool ShowPriorityInputs => SelectedDiscipline == SchedulingDiscipline.PreemptivePriority;
    public bool ShowStochasticPriorityInputs => IsStochasticMode && ShowPriorityInputs;
    public bool ShowManualPriorityGuidance => IsManualMode && ShowPriorityInputs;
    public string ArrivalTimeColumnHeader => $"Arrival time ({SelectedTimeUnit.Name})";
    public string ServiceDurationColumnHeader => $"Service duration ({SelectedTimeUnit.Name})";
    public bool IsStochasticMode { get => !UseManualDataset; set => UseManualDataset = !value; }
    public bool IsManualMode => UseManualDataset;
    public bool ShowStochasticModelSettings => !UseManualDataset;
    public string SettingsSectionTitle => IsManualMode ? "Manual execution settings" : "Model and run settings";
    public bool IsSingleServerModel => SelectedModelType is QueueingModelType.MM1 or QueueingModelType.MG1 or QueueingModelType.GG1;
    public bool IsMultiServerModel => !IsSingleServerModel;
    public string ServerCountDescription => IsSingleServerModel ? "This model uses one server." : "Parallel servers (C)";

    [ObservableProperty] private QueueingModelType _selectedModelType = QueueingModelType.MM1;
    [ObservableProperty] private int _serverCount = 1;
    [ObservableProperty] private int _manualServerCount = 1;
    [ObservableProperty] private SchedulingDiscipline _selectedDiscipline = SchedulingDiscipline.FirstComeFirstServed;
    [ObservableProperty] private TimeUnitOption _selectedTimeUnit = new("Minutes", 60);
    [ObservableProperty] private int _randomSeed = 42;
    [ObservableProperty] private bool _useTimeHorizon = true;
    [ObservableProperty] private double _maxSimulationTime = 1000;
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
    [ObservableProperty] private string _preRunDetailsText = string.Empty;
    [ObservableProperty] private string _actionFeedbackText = string.Empty;
    [ObservableProperty] private bool _isConfigurationValid;

    public SimulationSetupViewModel(ISimulationEngine engine, IQueueingAnalysisService analysis,
        INavigationService? navigation = null, Func<string, bool>? confirmReplacement = null,
        SimulationRunStatus? runStatus = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
        _navigation = navigation;
        _confirmReplacement = confirmReplacement;
        _runStatus = runStatus;
        ArrivalDistributionEditor.SetTimeUnitLabel(SelectedTimeUnit.Name);
        ServiceDistributionEditor.SetTimeUnitLabel(SelectedTimeUnit.Name);
        ArrivalDistributionEditor.PropertyChanged += OnDistributionEditorChanged;
        ServiceDistributionEditor.PropertyChanged += OnDistributionEditorChanged;
        ManualCustomers.CollectionChanged += OnManualCustomersCollectionChanged;
        PropertyChanged += OnSetupPropertyChanged;
        UpdateModelRules();
        UpdatePreview();
    }

    partial void OnSelectedModelTypeChanged(QueueingModelType value)
    {
        OnPropertyChanged(nameof(IsSingleServerModel));
        OnPropertyChanged(nameof(IsMultiServerModel));
        OnPropertyChanged(nameof(ServerCountDescription));
        if (IsSingleServerModel) ServerCount = 1;
        UpdateModelRules();
    }
    partial void OnUseManualDatasetChanged(bool value)
    {
        OnPropertyChanged(nameof(IsManualMode));
        OnPropertyChanged(nameof(IsStochasticMode));
        OnPropertyChanged(nameof(ShowStochasticPriorityInputs));
        OnPropertyChanged(nameof(ShowManualPriorityGuidance));
        OnPropertyChanged(nameof(ShowStochasticModelSettings));
        OnPropertyChanged(nameof(SettingsSectionTitle));
        if (!_timeLimitTouched)
        {
            _changingModeTimeHorizon = true;
            if (value)
            {
                _timeHorizonBeforeManual = UseTimeHorizon;
                UseTimeHorizon = false;
            }
            else
            {
                UseTimeHorizon = _timeHorizonBeforeManual;
            }
            _changingModeTimeHorizon = false;
        }
        UpdateModelRules();
    }
    partial void OnUseTimeHorizonChanged(bool value)
    {
        if (!_changingModeTimeHorizon) _timeLimitTouched = true;
        UpdatePreview();
    }
    partial void OnSelectedDisciplineChanged(SchedulingDiscipline value)
    {
        OnPropertyChanged(nameof(ShowPriorityInputs));
        OnPropertyChanged(nameof(ShowStochasticPriorityInputs));
        OnPropertyChanged(nameof(ShowManualPriorityGuidance));
        OnPropertyChanged(nameof(IsSingleServerModel));
        OnPropertyChanged(nameof(IsMultiServerModel));
        OnPropertyChanged(nameof(ServerCountDescription));
        if (IsSingleServerModel) ServerCount = 1;
        UpdateModelRules();
    }
    partial void OnSelectedTimeUnitChanged(TimeUnitOption? oldValue, TimeUnitOption newValue)
    {
        if (oldValue is null) return;
        double factor = oldValue.SecondsPerUnit / newValue.SecondsPerUnit;
        ArrivalDistributionEditor.ConvertUnits(factor);
        ServiceDistributionEditor.ConvertUnits(factor);
        ArrivalDistributionEditor.SetTimeUnitLabel(newValue.Name);
        ServiceDistributionEditor.SetTimeUnitLabel(newValue.Name);
        MaxSimulationTime *= factor;
        OnPropertyChanged(nameof(ArrivalTimeColumnHeader));
        OnPropertyChanged(nameof(ServiceDurationColumnHeader));
        foreach (ManualCustomerInputRow row in ManualCustomers)
        {
            row.ArrivalTime *= factor;
            row.ServiceDuration *= factor;
        }
        UpdatePreview();
    }

    partial void OnRandomSeedChanged(int value) => UpdatePreview();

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
        ManualServerCount = SelectedExample.ServerCount;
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
            IReadOnlyList<ManualCustomerInputRow> imported = ParseManualCustomerCsv(File.ReadLines(dialog.FileName));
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

    public static IReadOnlyList<ManualCustomerInputRow> ParseManualCustomerCsv(IEnumerable<string> csvLines)
    {
        ArgumentNullException.ThrowIfNull(csvLines);
        string[] lines = csvLines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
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
        return imported;
    }

    [RelayCommand]
    private void ValidateConfiguration()
    {
        try
        {
            SimulationConfiguration config = BuildConfiguration();
            config.Validate();
            IsConfigurationValid = true;
            ValidationMessage = string.Empty;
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
        object engineGate = _runStatus?.SyncRoot ?? _engine;
        bool active;
        SimulationState engineState;
        lock (engineGate)
        {
            active = _runStatus?.IsActive == true;
            engineState = _engine.State;
        }
        if (active)
        {
            IsConfigurationValid = false;
            ValidationMessage = "A simulation is actively running. Stop it from Live Simulation before preparing another simulation.";
            return;
        }
        bool replaceConfirmed = false;
        if (engineState != SimulationState.NotStarted)
        {
            const string message = "Preparing this configuration will replace the current simulation and its results. Continue?";
            bool confirmed = _confirmReplacement?.Invoke(message) ??
                MessageBox.Show(message, "Replace current simulation?", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
            if (!confirmed)
            {
                ValidationMessage = "Preparation cancelled; the current simulation and its results are unchanged.";
                return;
            }
            replaceConfirmed = true;
        }
        try
        {
            SimulationConfiguration configuration = BuildConfiguration();
            lock (engineGate)
            {
                if (_runStatus?.IsActive == true)
                    throw new InvalidOperationException("A simulation started while this configuration was being prepared. Stop it before replacing the run.");
                if (_engine.State != SimulationState.NotStarted && !replaceConfirmed)
                    throw new InvalidOperationException("The current run changed while confirmation was pending. Review it before preparing another simulation.");
                _engine.Initialize(configuration);
            }
            ValidationMessage = UseManualDataset
                ? $"Initialized {ManualCustomers.Count} manual customers; no stochastic arrivals will be generated."
                : $"Initialized {SelectedModelType} with seed {RandomSeed} and {ServerCount} server(s).";
            _navigation?.NavigateTo<DashboardViewModel>();
            if (_navigation?.CurrentViewModel is DashboardViewModel dashboard)
                dashboard.RefreshFromEngine();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException)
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
            ModelType = UseManualDataset && ManualServerCount > 1 ? QueueingModelType.MMC : SelectedModelType,
            ServerCount = UseManualDataset ? ManualServerCount : ServerCount,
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
            ArrivalDistribution = ArrivalDistributionEditor.Build(validate: !UseManualDataset),
            ServiceDistribution = ServiceDistributionEditor.Build(validate: !UseManualDataset)
        };
        config.Validate();
        return config;
    }

    private void UpdateModelRules()
    {
        if (UseManualDataset)
        {
            ModelInstruction = "Manual mode uses only the supplied customer rows; choose the number of servers and scheduling discipline below.";
            UpdatePreview();
            return;
        }
        bool generalArrival = SelectedModelType is QueueingModelType.GG1 or QueueingModelType.GGC;
        bool generalService = SelectedModelType is QueueingModelType.MG1 or QueueingModelType.MGC or QueueingModelType.GG1 or QueueingModelType.GGC;
        string modelInstruction;
        if (SelectedDiscipline == SchedulingDiscipline.PreemptivePriority)
        {
            modelInstruction = "Preemptive-resume priority is supported by the selected simulation model. Exact steady-state priority formulas are available only for M/M/1.";
        }
        else modelInstruction = SelectedModelType switch
        {
            QueueingModelType.MM1 => "M/M/1 requires exponential interarrivals and service times.",
            QueueingModelType.MG1 => "M/G/1 requires exponential interarrivals and a supported general service distribution.",
            QueueingModelType.GG1 => "G/G/1 accepts supported general distributions for both interarrivals and service.",
            QueueingModelType.MMC => "M/M/C requires exponential interarrivals and service times.",
            QueueingModelType.MGC => "M/G/C requires exponential interarrivals and a supported general service distribution.",
            QueueingModelType.GGC => "G/G/C accepts supported general distributions for both interarrivals and service.",
            _ => string.Empty
        };

        _updatingModelRules = true;
        bool arrivalAdjusted;
        bool serviceAdjusted;
        try
        {
            arrivalAdjusted = ArrivalDistributionEditor.SetAllowed(generalArrival
                ? GeneralArrivalDistributions
                : [DistributionType.Exponential]);
            serviceAdjusted = ServiceDistributionEditor.SetAllowed(generalService
                ? ConcreteDistributions
                : [DistributionType.Exponential]);
        }
        finally
        {
            _updatingModelRules = false;
        }

        var adjustedInputs = new List<string>();
        if (arrivalAdjusted) adjustedInputs.Add("arrival");
        if (serviceAdjusted) adjustedInputs.Add("service");
        ModelInstruction = adjustedInputs.Count == 0
            ? modelInstruction
            : $"{modelInstruction} The selected {string.Join(" and ", adjustedInputs)} distribution was changed to Exponential because {SelectedModelType} requires it. Other distribution parameters were retained.";
        UpdatePreview();
    }

    private static readonly DistributionType[] ConcreteDistributions =
    [DistributionType.Exponential, DistributionType.Deterministic, DistributionType.Uniform,
     DistributionType.Normal, DistributionType.Gamma, DistributionType.Erlang, DistributionType.Empirical];

    private static readonly DistributionType[] GeneralArrivalDistributions =
    [DistributionType.Exponential, DistributionType.Deterministic, DistributionType.Uniform,
     DistributionType.Normal, DistributionType.Gamma, DistributionType.Erlang, DistributionType.Empirical,
     DistributionType.Poisson];

    private void UpdatePreview()
    {
        if (_updatingPreview) return;
        _updatingPreview = true;
        try
        {
            SimulationConfiguration config = BuildConfiguration();
            if (UseManualDataset)
            {
                TrafficIntensityText = "Offered load and steady-state stability are not defined for finite manual customer data.";
                StabilityText = "Theory unavailable for finite manual datasets.";
                PreRunDetailsText = "Manual input is a finite supplied customer list, so stochastic steady-state queueing metrics do not apply.";
            }
            else
            {
                QueueingAnalysisResult analysis = _analysis.Analyze(config);
                QueueingStabilityInfo load = config.GetStabilityInfo();
                double offeredLoad = load.ArrivalRate / load.ServiceRatePerServer;
                double rho = offeredLoad / ServerCount;
                TrafficIntensityText = $"Offered load a = λ/μ = λ·E[S] = {offeredLoad:F4}; per-server traffic intensity ρ = a/C = {rho:F4}";
                StabilityText = analysis.Stability switch
                {
                    QueueStabilityStatus.Stable => "Stable steady state",
                    QueueStabilityStatus.Critical => "Critical load; finite steady-state queue means do not exist",
                    QueueStabilityStatus.Overloaded => "Overloaded; no finite steady-state queue means",
                    _ => "Stability unavailable"
                };
                string unit = SelectedTimeUnit.Name.ToLowerInvariant();
                string rateUnit = unit.EndsWith('s') ? unit[..^1] : unit;
                PreRunDetailsText = $"λ = {Metric(analysis.ArrivalRate)} arrivals per {rateUnit}; μ = {Metric(analysis.ServiceRatePerServer)} services per server per {rateUnit}.{Environment.NewLine}" +
                    $"P₀ = {Metric(analysis.ProbabilitySystemEmpty)}; Lq = {Metric(analysis.MeanQueueLength)}; L = {Metric(analysis.MeanNumberInSystem)}; Wq = {Metric(analysis.MeanWaitingTime)}; W = {Metric(analysis.MeanTurnaroundTime)} {unit}.";
            }
            IsConfigurationValid = true;
            UpdateActionFeedback();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or FormatException or OverflowException)
        {
            TrafficIntensityText = "Offered load: configuration needs attention.";
            StabilityText = string.Empty;
            PreRunDetailsText = UseManualDataset
                ? "Check the manual rows and the selected scheduling options."
                : "Check the distribution parameters and queueing model compatibility.";
            IsConfigurationValid = false;
            ValidationMessage = ex.Message;
            UpdateActionFeedback(ex.Message);
        }
        finally { _updatingPreview = false; }
    }

    private void OnSetupPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_updatingPreview || !IsConfigurationInputProperty(e.PropertyName)) return;
        ValidationMessage = string.Empty;
        UpdatePreview();
    }

    private static bool IsConfigurationInputProperty(string? name) => name is
        nameof(SelectedModelType) or nameof(ServerCount) or nameof(ManualServerCount) or nameof(SelectedDiscipline) or nameof(SelectedTimeUnit) or
        nameof(RandomSeed) or nameof(UseTimeHorizon) or nameof(MaxSimulationTime) or nameof(UseMaxCustomers) or
        nameof(MaxCustomers) or nameof(FirstArrivalAtTimeZero) or nameof(UseManualDataset) or nameof(SelectedExample) or
        nameof(Priority1Probability) or nameof(Priority2Probability) or nameof(Priority3Probability);

    private void OnDistributionEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        ValidationMessage = string.Empty;
        if (!_updatingModelRules) UpdatePreview();
    }

    private void OnManualCustomersCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (ManualCustomerInputRow row in _observedManualRows.Where(row => !ManualCustomers.Contains(row)).ToArray())
        {
            row.PropertyChanged -= OnManualCustomerChanged;
            _observedManualRows.Remove(row);
        }
        foreach (ManualCustomerInputRow row in ManualCustomers)
        {
            if (_observedManualRows.Add(row)) row.PropertyChanged += OnManualCustomerChanged;
        }
        ValidationMessage = string.Empty;
        UpdatePreview();
    }

    private void OnManualCustomerChanged(object? sender, PropertyChangedEventArgs e)
    {
        ValidationMessage = string.Empty;
        UpdatePreview();
    }

    partial void OnValidationMessageChanged(string value) => UpdateActionFeedback();

    private void UpdateActionFeedback(string? inputError = null)
    {
        if (!IsConfigurationValid)
        {
            string error = inputError ?? ValidationMessage;
            ActionFeedbackText = string.IsNullOrWhiteSpace(error)
                ? "Needs attention: correct the configuration values."
                : $"Needs attention: {error}";
            return;
        }

        string details = UseManualDataset
            ? $"{ManualCustomers.Count} customer(s) · valid · {ManualTerminationSummary()}"
            : $"Valid configuration · {TrafficIntensityText}{Environment.NewLine}{StabilityText}";
        ActionFeedbackText = string.IsNullOrWhiteSpace(ValidationMessage)
            ? details : details + Environment.NewLine + ValidationMessage;
    }

    private string ManualTerminationSummary() => UseTimeHorizon
        ? $"time horizon {MaxSimulationTime:G6} {SelectedTimeUnit.Name}"
        : "runs through the supplied customers";

    private static string Metric(QueueingAnalysisMetric metric) => metric.Value?.ToString("G6", CultureInfo.InvariantCulture) ?? metric.Status.ToString();
}

public sealed record SchedulingOption(SchedulingDiscipline Discipline, string DisplayName);

