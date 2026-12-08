using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Drawing;
using LiveChartsCore.Kernel;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Drawing.Geometries;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;
using SkiaSharp;

namespace QueueSimulator.Desktop.ViewModels;

public sealed record PriorityLegendChip(string Label, string ColorHex);

public sealed partial class AnalyticsViewModel : ObservableObject
{
    /// <summary>
    /// Datasets up to this many completed customers render as readable bars; larger datasets switch to scatter points.
    /// </summary>
    public const int AdaptiveBarChartCustomerThreshold = 30;

    private static readonly SKColor AccentBlueColor = new(37, 99, 235);
    private static readonly SKColor AccentBlueFillColor = new(59, 130, 246);
    private static readonly SKColor AccentBlueAreaColor = new(37, 99, 235, 36);
    private static readonly SKColor AxisTitleColor = new(15, 23, 42);
    private static readonly SKColor AxisLabelColor = new(51, 65, 85);
    private static readonly SKColor GridlineColor = new(226, 232, 240);
    private static readonly SKColor ReferenceLineColor = new(100, 116, 139);

    private static readonly (SKColor Color, string Hex)[] PriorityPalette =
    [
        (new SKColor(37, 99, 235), "#2563EB"),   // P1 (Highest) - Royal Blue
        (new SKColor(217, 119, 6), "#D97706"),   // P2 - Warm Amber
        (new SKColor(5, 150, 105), "#059669"),   // P3 - Emerald
        (new SKColor(124, 58, 237), "#7C3AED"),  // P4 - Violet
        (new SKColor(220, 38, 38), "#DC2626")    // P5+ - Crimson
    ];

    private static readonly HashSet<string> PercentageComparisonMetrics = new(StringComparer.OrdinalIgnoreCase)
    {
        "Overall capacity utilization",
        "Probability system empty",
        "Arrival-based initial waiting probability",
        "Fraction of time all servers are busy"
    };

    private readonly ISimulationEngine _engine;
    private readonly ISimulationVisualizationDataService _visualizations;
    private readonly IQueueingAnalysisService _analysis;
    private readonly SimulationRunStatus _runStatus;

    public ObservableCollection<TheoryComparisonRow> TheoryRows { get; } = [];

    public ObservableCollection<PriorityLegendChip> PriorityLegendChips { get; } = [];

    [ObservableProperty] private int _totalArrivals;
    [ObservableProperty] private int _completedCustomers;
    [ObservableProperty] private double _averageWaitingTime;
    [ObservableProperty] private double _averageTurnaroundTime;
    [ObservableProperty] private double _averageInterarrivalTime;
    [ObservableProperty] private double _timeWeightedAverageQueueLength;
    [ObservableProperty] private int _maxObservedQueueLength;

    [ObservableProperty] private ISeries[] _utilizationSeries = [];
    [ObservableProperty] private Axis[] _xAxes = [CreateCategoricalAxis("Server", [])];
    [ObservableProperty] private Axis[] _yAxes = [CreatePercentageAxis("Utilization")];
    [ObservableProperty] private bool _hasUtilizationData;
    [ObservableProperty] private string _utilizationChartTitle = "Server Utilization";
    [ObservableProperty] private string _utilizationSummary = string.Empty;
    [ObservableProperty] private string _utilizationEmptyMessage = "No server utilization observations yet. Initialize and run a simulation to inspect capacity usage.";

    [ObservableProperty] private ISeries[] _waitingSeries = [];
    [ObservableProperty] private Axis[] _waitingXAxes = [new Axis { Name = "Customer (arrival order)" }];
    [ObservableProperty] private Axis[] _waitingYAxes = [new Axis { Name = "Waiting time (simulation time units)", MinLimit = 0 }];
    [ObservableProperty] private RectangularSection[] _waitingSections = [];
    [ObservableProperty] private bool _hasWaitingData;
    [ObservableProperty] private string _waitingEmptyMessage = "No completed customers yet. Run a simulation to view waiting times.";
    [ObservableProperty] private string _waitingChartTitle = "Customer Waiting Time";
    [ObservableProperty] private string _waitingMeanSummary = string.Empty;

    [ObservableProperty] private ISeries[] _arrivalSeries = [];
    [ObservableProperty] private Axis[] _arrivalXAxes = [new Axis { Name = "Arrival timestamp (simulation time units)" }];
    [ObservableProperty] private Axis[] _arrivalYAxes = [new Axis { Name = "Interarrival duration (simulation time units)", MinLimit = 0 }];
    [ObservableProperty] private RectangularSection[] _arrivalSections = [];
    [ObservableProperty] private bool _hasArrivalGapData;
    [ObservableProperty] private string _arrivalEmptyMessage = "At least two customer arrivals are required to observe interarrival gaps.";
    [ObservableProperty] private string _arrivalChartTitle = "Arrival Gaps (Interarrival Time)";
    [ObservableProperty] private string _arrivalMeanSummary = string.Empty;

    [ObservableProperty] private ISeries[] _turnaroundSeries = [];
    [ObservableProperty] private Axis[] _turnaroundXAxes = [new Axis { Name = "Customer (arrival order)" }];
    [ObservableProperty] private Axis[] _turnaroundYAxes = [new Axis { Name = "Turnaround time (simulation time units)", MinLimit = 0 }];
    [ObservableProperty] private RectangularSection[] _turnaroundSections = [];
    [ObservableProperty] private bool _hasTurnaroundData;
    [ObservableProperty] private string _turnaroundEmptyMessage = "No completed customers yet. Run a simulation to view turnaround times.";
    [ObservableProperty] private string _turnaroundChartTitle = "Customer Turnaround Time";
    [ObservableProperty] private string _turnaroundMeanSummary = string.Empty;

    [ObservableProperty] private ISeries[] _queueSeries = [];
    [ObservableProperty] private Axis[] _queueXAxes = [new Axis { Name = "Simulation time (units)", MinLimit = 0 }];
    [ObservableProperty] private Axis[] _queueYAxes = [new Axis { Name = "Waiting customers (count)", MinLimit = 0 }];
    [ObservableProperty] private RectangularSection[] _queueSections = [];
    [ObservableProperty] private bool _hasQueueLengthData;
    [ObservableProperty] private string _queueChartTitle = "Queue Length Over Time";
    [ObservableProperty] private string _queueMeanSummary = string.Empty;
    [ObservableProperty] private string _queueEmptyMessage = "No queue-length observations yet. Initialize and run a simulation to view waiting queue history.";

    [ObservableProperty] private ISeries[] _priorityWaitingSeries = [];
    [ObservableProperty] private Axis[] _priorityWaitingXAxes = [new Axis { Name = "Priority class (lower number = higher priority)" }];
    [ObservableProperty] private Axis[] _priorityWaitingYAxes = [new Axis { Name = "Mean wait (time units)", MinLimit = 0 }];
    [ObservableProperty] private ISeries[] _priorityTurnaroundSeries = [];
    [ObservableProperty] private Axis[] _priorityTurnaroundXAxes = [new Axis { Name = "Priority class (lower number = higher priority)" }];
    [ObservableProperty] private Axis[] _priorityTurnaroundYAxes = [new Axis { Name = "Mean turnaround (time units)", MinLimit = 0 }];
    [ObservableProperty] private bool _hasPriorityChartData;
    [ObservableProperty] private string _priorityEmptyMessage = "No completed priority-class customers yet.";

    [ObservableProperty] private IReadOnlyList<GanttLaneData> _ganttLanes = [];
    [ObservableProperty] private bool _priorityGraphsApplicable;
    [ObservableProperty] private double _observationHorizon;
    [ObservableProperty] private string _cohortDescription = "No completed customers yet.";
    [ObservableProperty] private string _arrivalDescription = "The first arrival has no preceding interarrival duration.";
    [ObservableProperty] private string _queueAreaDescription = "Queue area: 0 customer-time units.";
    [ObservableProperty] private string _priorityDescription = "Priority graphs apply only to preemptive-priority simulations.";
    [ObservableProperty] private string _analysisSummary = "Initialize a simulation to calculate theoretical reference values.";
    [ObservableProperty] private string _analysisMethodBadge = string.Empty;
    [ObservableProperty] private string _analysisMomentsSummary = string.Empty;
    [ObservableProperty] private string _analysisAssumptions = string.Empty;
    [ObservableProperty] private string _timeUnitLabel = "simulation time units";

    public AnalyticsViewModel(ISimulationEngine engine, ISimulationVisualizationDataService visualizations,
        IQueueingAnalysisService analysis, SimulationRunStatus? runStatus = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _visualizations = visualizations ?? throw new ArgumentNullException(nameof(visualizations));
        _analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
        _runStatus = runStatus ?? new SimulationRunStatus();
        Refresh();
    }

    [RelayCommand]
    public void Refresh()
    {
        SimulationStatistics stats;
        SimulationConfiguration? configuration;
        IReadOnlyList<SimulationTraceRecord> trace;
        lock (_runStatus.SyncRoot)
        {
            stats = _engine.GetSnapshot();
            configuration = _engine.Configuration;
            trace = _engine.Trace;
        }

        TimeUnitLabel = configuration?.TimeUnitLabel ?? "simulation time units";
        SimulationVisualizationData data = _visualizations.Create(stats, trace, configuration);
        RefreshTheory(stats, configuration);

        TotalArrivals = stats.TotalArrivals;
        CompletedCustomers = stats.CompletedCustomers;
        AverageWaitingTime = stats.AverageWaitingTime;
        AverageTurnaroundTime = stats.AverageTurnaroundTime;
        AverageInterarrivalTime = stats.AverageInterarrivalTime;
        TimeWeightedAverageQueueLength = stats.TimeWeightedAverageQueueLength;
        MaxObservedQueueLength = stats.MaxObservedQueueLength;
        GanttLanes = data.GanttLanes;
        PriorityGraphsApplicable = data.PriorityGraphsApplicable;
        ObservationHorizon = data.ObservationHorizon;

        CohortDescription = data.CompletedCustomerCount > 0
            ? $"Completed-customer cohort only (n = {data.CompletedCustomerCount} of {stats.TotalArrivals} admitted), ordered by arrival. Unfinished customers are excluded rather than plotted as zero."
            : "No completed customers yet. Unfinished customer waiting and turnaround values are unavailable.";
        ArrivalDescription = "X: actual arrival timestamp; Y: recorded gap from the previous arrival. The first arrival has no interarrival value; simultaneous arrivals retain zero gaps.";
        QueueAreaDescription = $"Exact step history of waiting customers over [0, {data.ObservationHorizon:0.####}] {TimeUnitLabel}. Queue area: {data.QueueArea:F4} customer-{TimeUnitLabel}.";

        BuildUtilizationChart(stats);
        BuildWaitingChart(data, stats.TotalArrivals);
        BuildArrivalGapsChart(data, stats.TotalArrivals);
        BuildTurnaroundChart(data, stats.TotalArrivals);
        BuildQueueLengthChart(data, stats);
        BuildPriorityCharts(data, stats);
    }

    private void BuildUtilizationChart(SimulationStatistics stats)
    {
        if (stats.ServerUtilizations.Count == 0 || stats.TotalSimulationTime <= 0)
        {
            HasUtilizationData = false;
            UtilizationSeries = [];
            UtilizationSummary = string.Empty;
            UtilizationEmptyMessage = stats.TotalSimulationTime <= 0 && stats.ServerUtilizations.Count > 0
                ? "Run or step the simulation forward to observe server utilization."
                : "No server utilization observations yet. Initialize and run a simulation to inspect capacity usage.";
            return;
        }

        HasUtilizationData = true;
        KeyValuePair<int, double>[] ordered = stats.ServerUtilizations
            .OrderBy(kvp => kvp.Key)
            .ToArray();

        double[] values = ordered.Select(kvp => kvp.Value).ToArray();
        string[] labels = ordered.Select(kvp => $"S{kvp.Key}").ToArray();

        UtilizationChartTitle = ordered.Length == 1
            ? "Server Utilization (Single Server)"
            : $"Server Utilization ({ordered.Length} Parallel Servers)";
        UtilizationSummary = $"Overall capacity utilization = {stats.OverallCapacityUtilization * 100:F2}%  |  Observation window: {stats.TotalSimulationTime:0.####} {TimeUnitLabel}";

        XAxes = [CreateCategoricalAxis("Server", labels, minLimit: -0.5, maxLimit: labels.Length - 0.5)];
        YAxes = [CreatePercentageAxis("Utilization (%)")];

        UtilizationSeries =
        [
            new ColumnSeries<double>
            {
                Name = "Server Utilization",
                Values = values,
                Fill = CreateAccentFillPaint(),
                Stroke = null,
                MaxBarWidth = 68,
                Rx = 4,
                Ry = 4,
                DataLabelsPaint = new SolidColorPaint(AxisTitleColor),
                DataLabelsSize = 12,
                DataLabelsPosition = DataLabelsPosition.Top,
                DataLabelsFormatter = point => $"{point.Coordinate.PrimaryValue * 100:F2}%",
                YToolTipLabelFormatter = point =>
                {
                    int idx = Math.Clamp(point.Index, 0, labels.Length - 1);
                    return $"{labels[idx]}: {point.Coordinate.PrimaryValue * 100:F2}%";
                }
            }
        ];
    }

    private void BuildWaitingChart(SimulationVisualizationData data, int totalArrivals)
    {
        CustomerMetricPoint[] cohort = data.WaitingTime
            .Where(point => point.IsCompleted && point.Value.HasValue)
            .ToArray();

        if (cohort.Length == 0)
        {
            HasWaitingData = false;
            WaitingSeries = [];
            WaitingSections = [];
            WaitingMeanSummary = string.Empty;
            WaitingEmptyMessage = totalArrivals == 0
                ? "No waiting-time observations yet. Initialize and run a simulation to view completed-customer waiting times."
                : $"No completed customers yet ({totalArrivals} admitted, 0 completed). Unfinished customer values are unavailable and are not plotted as zero.";
            return;
        }

        HasWaitingData = true;
        double mean = cohort.Average(point => point.Value!.Value);
        double maxY = cohort.Max(point => point.Value!.Value);
        bool useBars = cohort.Length <= AdaptiveBarChartCustomerThreshold;

        WaitingChartTitle = useBars
            ? $"Customer Waiting Time — Bar View (n = {cohort.Length})"
            : $"Customer Waiting Time — Scatter View (n = {cohort.Length})";
        WaitingMeanSummary = $"Completed cohort: n = {cohort.Length}  |  Mean waiting = {mean:0.####} {TimeUnitLabel}";

        if (useBars)
        {
            WaitingSeries =
            [
                new ColumnSeries<CustomerMetricPoint>
                {
                    Name = "Waiting time",
                    Values = cohort,
                    Mapping = (point, index) => new(index, point.Value!.Value),
                    Fill = CreateAccentFillPaint(),
                    Stroke = null,
                    MaxBarWidth = 34,
                    Rx = 3,
                    Ry = 3,
                    YToolTipLabelFormatter = chartPoint => FormatCustomerTooltip(chartPoint)
                }
            ];

            WaitingXAxes =
            [
                CreateCategoricalAxis(
                    "Customer (arrival order)",
                    cohort.Select(point => $"C{point.CustomerId}").ToArray(),
                    minLimit: -0.5,
                    maxLimit: cohort.Length - 0.5)
            ];

            WaitingYAxes = [CreateNumericAxis($"Waiting time ({TimeUnitLabel})", minLimit: 0, maxLimit: maxY == 0 ? 1 : null)];
        }
        else
        {
            WaitingSeries =
            [
                new ScatterSeries<CustomerMetricPoint>
                {
                    Name = "Waiting time",
                    Values = cohort,
                    Mapping = (point, index) => new(index + 1, point.Value!.Value),
                    Fill = CreateAccentSolidPaint(),
                    Stroke = null,
                    GeometrySize = 7,
                    YToolTipLabelFormatter = chartPoint => FormatCustomerTooltip(chartPoint)
                }
            ];

            WaitingXAxes = [CreateNumericAxis("Completed customer sequence (arrival order)", minLimit: 0.5, maxLimit: cohort.Length + 0.5)];
            WaitingYAxes = [CreateUnclippedNonNegativeAxis($"Waiting time ({TimeUnitLabel})", maxY)];
        }

        WaitingSections = [CreateMeanReferenceSection(mean)];
    }

    private void BuildArrivalGapsChart(SimulationVisualizationData data, int totalArrivals)
    {
        ArrivalMetricPoint[] gaps = data.Arrivals
            .Where(point => point.InterarrivalTime.HasValue)
            .ToArray();

        if (gaps.Length == 0)
        {
            HasArrivalGapData = false;
            ArrivalSeries = [];
            ArrivalSections = [];
            ArrivalMeanSummary = string.Empty;
            ArrivalEmptyMessage = totalArrivals <= 1
                ? "At least two customer arrivals are required to observe interarrival gaps (the first arrival has no preceding gap)."
                : "No interarrival observations are available.";
            return;
        }

        HasArrivalGapData = true;
        double mean = gaps.Average(point => point.InterarrivalTime!.Value);
        double maxArrival = gaps.Max(point => point.ArrivalTime);
        double maxGap = gaps.Max(point => point.InterarrivalTime!.Value);
        double xPad = maxArrival > 0 ? Math.Max(0.25, maxArrival * 0.03) : 0.25;

        ArrivalChartTitle = $"Arrival Gaps (Interarrival Time, n = {gaps.Length})";
        ArrivalMeanSummary = $"Observed gaps: n = {gaps.Length} (first arrival excluded)  |  Mean interarrival = {mean:0.####} {TimeUnitLabel}";

        ArrivalSeries =
        [
            new ScatterSeries<ArrivalMetricPoint>
            {
                Name = "Interarrival gap",
                Values = gaps,
                Mapping = (point, _) => new(point.ArrivalTime, point.InterarrivalTime!.Value),
                Fill = CreateAccentSolidPaint(),
                Stroke = new SolidColorPaint(new SKColor(30, 64, 175)) { StrokeThickness = 1 },
                GeometrySize = 8,
                YToolTipLabelFormatter = chartPoint => FormatArrivalTooltip(chartPoint)
            }
        ];

        ArrivalXAxes =
        [
            CreateUnclippedNonNegativeAxis(
                $"Arrival timestamp ({TimeUnitLabel})",
                maxArrival,
                explicitMinLimit: -xPad,
                explicitMaxLimit: maxArrival + xPad)
        ];
        ArrivalYAxes = [CreateUnclippedNonNegativeAxis($"Interarrival duration ({TimeUnitLabel})", maxGap)];
        ArrivalSections = [CreateMeanReferenceSection(mean)];
    }

    private void BuildTurnaroundChart(SimulationVisualizationData data, int totalArrivals)
    {
        CustomerMetricPoint[] cohort = data.TurnaroundTime
            .Where(point => point.IsCompleted && point.Value.HasValue)
            .ToArray();

        if (cohort.Length == 0)
        {
            HasTurnaroundData = false;
            TurnaroundSeries = [];
            TurnaroundSections = [];
            TurnaroundMeanSummary = string.Empty;
            TurnaroundEmptyMessage = totalArrivals == 0
                ? "No turnaround-time observations yet. Initialize and run a simulation to view completed-customer turnaround times."
                : $"No completed customers yet ({totalArrivals} admitted, 0 completed). Unfinished customer values are unavailable and are not plotted as zero.";
            return;
        }

        HasTurnaroundData = true;
        double mean = cohort.Average(point => point.Value!.Value);
        double maxY = cohort.Max(point => point.Value!.Value);
        bool useBars = cohort.Length <= AdaptiveBarChartCustomerThreshold;

        TurnaroundChartTitle = useBars
            ? $"Customer Turnaround Time — Bar View (n = {cohort.Length})"
            : $"Customer Turnaround Time — Scatter View (n = {cohort.Length})";
        TurnaroundMeanSummary = $"Completed cohort: n = {cohort.Length}  |  Mean turnaround = {mean:0.####} {TimeUnitLabel}";

        if (useBars)
        {
            TurnaroundSeries =
            [
                new ColumnSeries<CustomerMetricPoint>
                {
                    Name = "Turnaround time",
                    Values = cohort,
                    Mapping = (point, index) => new(index, point.Value!.Value),
                    Fill = CreateAccentFillPaint(),
                    Stroke = null,
                    MaxBarWidth = 34,
                    Rx = 3,
                    Ry = 3,
                    YToolTipLabelFormatter = chartPoint => FormatCustomerTooltip(chartPoint)
                }
            ];

            TurnaroundXAxes =
            [
                CreateCategoricalAxis(
                    "Customer (arrival order)",
                    cohort.Select(point => $"C{point.CustomerId}").ToArray(),
                    minLimit: -0.5,
                    maxLimit: cohort.Length - 0.5)
            ];

            TurnaroundYAxes = [CreateNumericAxis($"Turnaround time ({TimeUnitLabel})", minLimit: 0, maxLimit: maxY == 0 ? 1 : null)];
        }
        else
        {
            TurnaroundSeries =
            [
                new ScatterSeries<CustomerMetricPoint>
                {
                    Name = "Turnaround time",
                    Values = cohort,
                    Mapping = (point, index) => new(index + 1, point.Value!.Value),
                    Fill = CreateAccentSolidPaint(),
                    Stroke = null,
                    GeometrySize = 7,
                    YToolTipLabelFormatter = chartPoint => FormatCustomerTooltip(chartPoint)
                }
            ];

            TurnaroundXAxes = [CreateNumericAxis("Completed customer sequence (arrival order)", minLimit: 0.5, maxLimit: cohort.Length + 0.5)];
            TurnaroundYAxes = [CreateUnclippedNonNegativeAxis($"Turnaround time ({TimeUnitLabel})", maxY)];
        }

        TurnaroundSections = [CreateMeanReferenceSection(mean)];
    }

    private void BuildQueueLengthChart(SimulationVisualizationData data, SimulationStatistics stats)
    {
        if (data.QueueLength.Count == 0 || data.ObservationHorizon <= 0)
        {
            HasQueueLengthData = false;
            QueueSeries = [];
            QueueSections = [];
            QueueMeanSummary = string.Empty;
            QueueEmptyMessage = "No queue-length observations yet. Initialize and run a simulation to view waiting queue history.";
            return;
        }

        HasQueueLengthData = true;
        QueueChartTitle = "Queue Length Over Time (Waiting Customers)";
        QueueMeanSummary = $"Time-weighted mean Lq = {stats.TimeWeightedAverageQueueLength:F4} customers  |  Peak queue = {stats.MaxObservedQueueLength}";

        QueueSeries =
        [
            new StepLineSeries<ObservablePoint>
            {
                Name = "Waiting queue length",
                Values = data.QueueLength.SelectMany(interval => new[]
                {
                    new ObservablePoint(interval.StartTime, interval.QueueLength),
                    new ObservablePoint(interval.EndTime, interval.QueueLength)
                }).ToArray(),
                Stroke = new SolidColorPaint(AccentBlueColor) { StrokeThickness = 2f },
                Fill = new SolidColorPaint(AccentBlueAreaColor),
                GeometrySize = 0
            }
        ];

        QueueXAxes = [CreateNumericAxis($"Simulation time ({TimeUnitLabel})", minLimit: 0, maxLimit: data.ObservationHorizon)];

        Axis queueYAxis = CreateNumericAxis(
            "Waiting customers (count)",
            minLimit: 0,
            maxLimit: stats.MaxObservedQueueLength == 0 ? 1 : null);
        queueYAxis.MinStep = 1;
        QueueYAxes = [queueYAxis];

        QueueSections = [CreateMeanReferenceSection(stats.TimeWeightedAverageQueueLength)];
    }

    private void BuildPriorityCharts(SimulationVisualizationData data, SimulationStatistics stats)
    {
        PriorityLegendChips.Clear();

        if (!data.PriorityGraphsApplicable)
        {
            HasPriorityChartData = false;
            PriorityWaitingSeries = [];
            PriorityTurnaroundSeries = [];
            PriorityDescription = "Priority graphs apply only to preemptive-priority simulations.";
            PriorityEmptyMessage = "Priority metrics are only active for Preemptive-Resume Priority runs.";
            return;
        }

        string unavailableNote = string.Join("; ", data.AverageWaitingByPriority
            .Where(point => !point.AverageValue.HasValue)
            .Select(point => $"Priority {point.Priority}: unavailable (0/{stats.PriorityStatistics.First(item => item.Priority == point.Priority).AdmittedCustomers} completed)"));

        PriorityDescription = string.IsNullOrWhiteSpace(unavailableNote)
            ? "Completed-customer class means (lower numeric value = higher scheduling priority)."
            : $"Completed-customer class means (lower numeric value = higher scheduling priority). {unavailableNote}";

        PriorityMetricPoint[] completedWaiting = data.AverageWaitingByPriority
            .Where(point => point.AverageValue.HasValue)
            .OrderBy(point => point.Priority)
            .ToArray();

        PriorityMetricPoint[] completedTurnaround = data.AverageTurnaroundByPriority
            .Where(point => point.AverageValue.HasValue)
            .OrderBy(point => point.Priority)
            .ToArray();

        if (completedWaiting.Length == 0 && completedTurnaround.Length == 0)
        {
            HasPriorityChartData = false;
            PriorityWaitingSeries = [];
            PriorityTurnaroundSeries = [];
            PriorityEmptyMessage = stats.TotalArrivals == 0
                ? "No priority-class observations yet. Run the simulation to compare waiting and turnaround across classes."
                : $"No completed priority-class customers yet ({stats.TotalArrivals} admitted). Unfinished classes are excluded rather than plotted as zero.";
            return;
        }

        HasPriorityChartData = true;
        foreach (PriorityMetricPoint point in completedWaiting)
        {
            (_, string hex) = GetPriorityColorInfo(point.Priority);
            string roleSuffix = point.Priority == 1 ? " (Highest)" : string.Empty;
            PriorityLegendChips.Add(new PriorityLegendChip($"P{point.Priority}{roleSuffix} · n={point.CompletedCustomers}", hex));
        }

        PriorityWaitingXAxes = [BuildPriorityAxis(completedWaiting)];
        PriorityWaitingYAxes = [CreateNumericAxis($"Mean wait ({TimeUnitLabel})", minLimit: 0, maxLimit: completedWaiting.Max(p => p.AverageValue!.Value) == 0 ? 1 : null, nameTextSize: 12.5)];
        PriorityWaitingSeries = BuildPrioritySeries(completedWaiting, "Mean waiting time");

        PriorityTurnaroundXAxes = [BuildPriorityAxis(completedTurnaround)];
        PriorityTurnaroundYAxes = [CreateNumericAxis($"Mean turnaround ({TimeUnitLabel})", minLimit: 0, maxLimit: completedTurnaround.Max(p => p.AverageValue!.Value) == 0 ? 1 : null, nameTextSize: 12.5)];
        PriorityTurnaroundSeries = BuildPrioritySeries(completedTurnaround, "Mean turnaround time");
    }

    private string FormatCustomerTooltip(ChartPoint<CustomerMetricPoint, RoundedRectangleGeometry, LabelGeometry> chartPoint)
    {
        CustomerMetricPoint? model = chartPoint.Model;
        if (model is null || !model.Value.HasValue)
        {
            return string.Empty;
        }

        return $"C{model.CustomerId}: {model.Value.Value:0.####} {TimeUnitLabel} (arrival t = {model.ArrivalTime:0.####})";
    }

    private string FormatCustomerTooltip(ChartPoint<CustomerMetricPoint, CircleGeometry, LabelGeometry> chartPoint)
    {
        CustomerMetricPoint? model = chartPoint.Model;
        if (model is null || !model.Value.HasValue)
        {
            return string.Empty;
        }

        return $"C{model.CustomerId}: {model.Value.Value:0.####} {TimeUnitLabel} (arrival t = {model.ArrivalTime:0.####})";
    }

    private string FormatArrivalTooltip(ChartPoint<ArrivalMetricPoint, CircleGeometry, LabelGeometry> chartPoint)
    {
        ArrivalMetricPoint? model = chartPoint.Model;
        if (model is null || !model.InterarrivalTime.HasValue)
        {
            return string.Empty;
        }

        return $"C{model.CustomerId}: gap = {model.InterarrivalTime.Value:0.####} {TimeUnitLabel} (at t = {model.ArrivalTime:0.####})";
    }

    private static SolidColorPaint CreateAccentSolidPaint() => new(AccentBlueColor);

    private static SolidColorPaint CreateAccentFillPaint() => new(AccentBlueFillColor);

    private static (SKColor Color, string Hex) GetPriorityColorInfo(int priority)
    {
        int idx = Math.Max(0, priority - 1) % PriorityPalette.Length;
        return PriorityPalette[idx];
    }

    private static Axis CreateCategoricalAxis(string name, string[] labels, double? minLimit = null, double? maxLimit = null) => new()
    {
        Name = name,
        Labels = labels,
        MinLimit = minLimit,
        MaxLimit = maxLimit,
        MinStep = 1,
        ForceStepToMin = true,
        NamePaint = new SolidColorPaint(AxisTitleColor),
        NameTextSize = 13,
        LabelsPaint = new SolidColorPaint(AxisLabelColor),
        TextSize = 11.5,
        SeparatorsPaint = new SolidColorPaint(GridlineColor) { StrokeThickness = 1 }
    };

    private static Axis CreateNumericAxis(string name, double? minLimit = null, double? maxLimit = null, double nameTextSize = 13) => new()
    {
        Name = name,
        MinLimit = minLimit,
        MaxLimit = maxLimit,
        NamePaint = new SolidColorPaint(AxisTitleColor),
        NameTextSize = nameTextSize,
        NamePadding = new Padding(0, 0, 6, 0),
        LabelsPaint = new SolidColorPaint(AxisLabelColor),
        TextSize = 11.5,
        SeparatorsPaint = new SolidColorPaint(GridlineColor) { StrokeThickness = 1 }
    };

    private static Axis CreateUnclippedNonNegativeAxis(
        string name,
        double maxObservedValue,
        double? explicitMinLimit = null,
        double? explicitMaxLimit = null)
    {
        double pad = maxObservedValue > 0 ? Math.Max(0.25, maxObservedValue * 0.05) : 0.25;
        return new Axis
        {
            Name = name,
            MinLimit = explicitMinLimit ?? -pad,
            MaxLimit = explicitMaxLimit ?? (maxObservedValue == 0 ? 1 : null),
            Labeler = value => value < -1e-9 ? string.Empty : value.ToString("0.##", CultureInfo.InvariantCulture),
            NamePaint = new SolidColorPaint(AxisTitleColor),
            NameTextSize = 13,
            NamePadding = new Padding(0, 0, 6, 0),
            LabelsPaint = new SolidColorPaint(AxisLabelColor),
            TextSize = 11.5,
            SeparatorsPaint = new SolidColorPaint(GridlineColor) { StrokeThickness = 1 }
        };
    }

    private static Axis CreatePercentageAxis(string name) => new()
    {
        Name = name,
        MinLimit = 0,
        MaxLimit = 1.1,
        CustomSeparators = [0.0, 0.2, 0.4, 0.6, 0.8, 1.0],
        Labeler = value => value <= 1.0001 ? $"{value * 100:0}%" : string.Empty,
        NamePaint = new SolidColorPaint(AxisTitleColor),
        NameTextSize = 13,
        NamePadding = new Padding(0, 0, 6, 0),
        LabelsPaint = new SolidColorPaint(AxisLabelColor),
        TextSize = 11.5,
        SeparatorsPaint = new SolidColorPaint(GridlineColor) { StrokeThickness = 1 }
    };

    private static RectangularSection CreateMeanReferenceSection(double meanValue) => new()
    {
        Yi = meanValue,
        Yj = meanValue,
        Stroke = new SolidColorPaint(ReferenceLineColor)
        {
            StrokeThickness = 1.6f,
            PathEffect = new DashEffect([6, 4])
        }
    };

    private static Axis BuildPriorityAxis(IReadOnlyList<PriorityMetricPoint> points) => CreateCategoricalAxis(
        "Priority class (lower = higher)",
        points.Select(point => $"P{point.Priority} (n={point.CompletedCustomers})").ToArray(),
        minLimit: -0.5,
        maxLimit: points.Count - 0.5);

    private ISeries[] BuildPrioritySeries(IReadOnlyList<PriorityMetricPoint> points, string name)
    {
        var series = new ColumnSeries<PriorityMetricPoint>
        {
            Name = name,
            Values = points,
            Mapping = (point, index) => new(index, point.AverageValue!.Value),
            Fill = CreateAccentFillPaint(),
            Stroke = null,
            MaxBarWidth = 52,
            Rx = 4,
            Ry = 4,
            DataLabelsPaint = new SolidColorPaint(AxisTitleColor),
            DataLabelsSize = 11.5,
            DataLabelsPosition = DataLabelsPosition.Top,
            DataLabelsFormatter = chartPoint => chartPoint.Model?.AverageValue is double val
                ? val.ToString("0.####", CultureInfo.InvariantCulture)
                : string.Empty,
            YToolTipLabelFormatter = chartPoint => chartPoint.Model is { AverageValue: double val } model
                ? $"Priority {model.Priority} (n = {model.CompletedCustomers}): {val:0.####} {TimeUnitLabel}"
                : string.Empty
        };

        series.PointMeasured += point =>
        {
            if (point.Model is not null && point.Visual is not null)
            {
                (SKColor color, _) = GetPriorityColorInfo(point.Model.Priority);
                point.Visual.Fill = new SolidColorPaint(color);
            }
        };

        return [series];
    }

    private void RefreshTheory(SimulationStatistics statistics, SimulationConfiguration? configuration)
    {
        TheoryRows.Clear();
        if (configuration is null)
        {
            AnalysisMethodBadge = string.Empty;
            AnalysisSummary = "Initialize a simulation to calculate theoretical reference values.";
            AnalysisMomentsSummary = string.Empty;
            AnalysisAssumptions = string.Empty;
            return;
        }

        string readableModel = FormatModelName(configuration.ModelType);
        string readableDiscipline = FormatDisciplineName(configuration.Discipline);

        if (configuration.ManualCustomers is not null)
        {
            AnalysisMethodBadge = "Finite manual dataset";
            AnalysisSummary = $"{readableModel}  ·  {configuration.ServerCount} server(s)  ·  {readableDiscipline}  ·  Steady-state theory unavailable for manual customer lists.";
            AnalysisMomentsSummary = "Observed simulation statistics remain exact for the supplied arrivals; theoretical formulas are not inferred from unused stochastic parameters.";
            AnalysisAssumptions = "- A finite manual arrival/service dataset does not define an infinite-horizon stochastic steady-state process.";
            return;
        }

        try
        {
            QueueingAnalysisResult analysis = _analysis.Analyze(configuration);
            SimulationTheoryComparison comparison = _analysis.Compare(statistics, analysis);

            AnalysisMethodBadge = $"{analysis.MethodName} ({FormatStabilityStatus(analysis.Stability)})";
            AnalysisSummary = $"{FormatModelName(analysis.ModelType)}  ·  {analysis.ServerCount} server(s)  ·  {FormatDisciplineName(analysis.Discipline)}  ·  Stability: {FormatStabilityStatus(analysis.Stability)}";
            AnalysisMomentsSummary =
                $"Moments: E[A] = {FormatScalar(analysis.MeanInterarrivalTime.Value)} {TimeUnitLabel}, " +
                $"Var(A) = {FormatScalar(analysis.ArrivalVariance.Value)}, " +
                $"E[S] = {FormatScalar(analysis.MeanServiceTime.Value)} {TimeUnitLabel}, " +
                $"Var(S) = {FormatScalar(analysis.ServiceVariance.Value)}, " +
                $"ρ = {FormatScalar(analysis.TrafficIntensity.Value)}. " +
                "Note: Finite simulation results reflect sample variation, empty initialization, and observation truncation, so they may differ from steady-state theory.";
            AnalysisAssumptions = string.Join(Environment.NewLine, analysis.AssumptionsAndLimitations.Select(text => "• " + text));

            foreach (AnalysisMetricComparison row in comparison.Metrics)
            {
                bool isPercentageMetric = PercentageComparisonMetrics.Contains(row.MetricName);
                string simulatedText = FormatComparisonValue(row.ActualValue, isPercentageMetric);
                string referenceText = FormatComparisonValue(row.ReferenceValue, isPercentageMetric);
                string classificationText = FormatReferenceStatus(row.ReferenceStatus);
                string signedDiffText = FormatSignedDifference(row.SignedDifference, isPercentageMetric);
                string absDiffText = FormatAbsoluteDifference(row.AbsoluteDifference, isPercentageMetric);
                string relErrorText = row.AbsolutePercentageError.HasValue
                    ? $"{row.AbsolutePercentageError.Value:F2}%"
                    : "—";

                string limitationText = row.Limitation ?? string.Empty;
                if (!row.ReferenceValue.HasValue && string.IsNullOrWhiteSpace(limitationText))
                {
                    limitationText = row.ReferenceStatus == AnalysisValueStatus.NoFiniteSteadyState
                        ? "No finite steady-state expectation exists when traffic intensity ρ ≥ 1."
                        : "Theoretical formula is unavailable for this configuration.";
                }

                TheoryRows.Add(new TheoryComparisonRow(
                    row.MetricName,
                    simulatedText,
                    referenceText,
                    classificationText,
                    signedDiffText,
                    absDiffText,
                    relErrorText,
                    row.ObservationDefinition,
                    limitationText));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            AnalysisMethodBadge = "Theoretical analysis unavailable";
            AnalysisSummary = $"{readableModel}  ·  {configuration.ServerCount} server(s)  ·  {readableDiscipline}  ·  {ex.Message}";
            AnalysisMomentsSummary = "Observed simulation metrics remain valid and unchanged.";
            AnalysisAssumptions = "• " + ex.Message;
        }
    }

    private static string FormatModelName(QueueingModelType modelType) => modelType switch
    {
        QueueingModelType.MM1 => "M/M/1",
        QueueingModelType.MG1 => "M/G/1",
        QueueingModelType.GG1 => "G/G/1",
        QueueingModelType.MMC => "M/M/C",
        QueueingModelType.MGC => "M/G/C",
        QueueingModelType.GGC => "G/G/C",
        _ => modelType.ToString()
    };

    private static string FormatDisciplineName(SchedulingDiscipline discipline) => discipline switch
    {
        SchedulingDiscipline.FirstComeFirstServed => "First-Come, First-Served (FCFS)",
        SchedulingDiscipline.NonPreemptivePriority => "Non-Preemptive Priority",
        SchedulingDiscipline.PreemptivePriority => "Preemptive-Resume Priority",
        _ => discipline.ToString()
    };

    private static string FormatStabilityStatus(QueueStabilityStatus stability) => stability switch
    {
        QueueStabilityStatus.Stable => "Stable (ρ < 1)",
        QueueStabilityStatus.Critical => "Critical (ρ = 1)",
        QueueStabilityStatus.Overloaded => "Overloaded (ρ > 1)",
        QueueStabilityStatus.Unavailable => "Unavailable",
        _ => stability.ToString()
    };

    private static string FormatReferenceStatus(AnalysisValueStatus status) => status switch
    {
        AnalysisValueStatus.Exact => "Exact",
        AnalysisValueStatus.Approximate => "Approximate",
        AnalysisValueStatus.Unavailable => "Unavailable",
        AnalysisValueStatus.NoFiniteSteadyState => "No finite steady state",
        _ => status.ToString()
    };

    private static string FormatComparisonValue(double? value, bool isPercentageMetric)
    {
        if (!value.HasValue)
        {
            return "—";
        }

        return isPercentageMetric
            ? $"{value.Value * 100:F2}%"
            : FormatScalar(value.Value);
    }

    private static string FormatSignedDifference(double? value, bool isPercentageMetric)
    {
        if (!value.HasValue)
        {
            return "—";
        }

        if (isPercentageMetric)
        {
            double pp = value.Value * 100;
            return $"{pp:+0.00;-0.00;0.00} pp";
        }

        return value.Value >= 0
            ? $"+{FormatScalar(value.Value)}"
            : FormatScalar(value.Value);
    }

    private static string FormatAbsoluteDifference(double? value, bool isPercentageMetric)
    {
        if (!value.HasValue)
        {
            return "—";
        }

        return isPercentageMetric
            ? $"{value.Value * 100:F2} pp"
            : FormatScalar(value.Value);
    }

    private static string FormatScalar(double? value)
    {
        if (!value.HasValue)
        {
            return "—";
        }

        double v = value.Value;
        double abs = Math.Abs(v);
        if (abs == 0 || (abs >= 1e-4 && abs < 1e6))
        {
            return v.ToString("F4", CultureInfo.InvariantCulture);
        }

        return v.ToString("G5", CultureInfo.InvariantCulture);
    }
}
