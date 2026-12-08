using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore.Defaults;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Models;
using QueueSimulator.Core.Enums;
using QueueSimulator.Desktop.Services;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class AnalyticsViewModel : ObservableObject
{
    private readonly ISimulationEngine _engine;
    private readonly ISimulationVisualizationDataService _visualizations;
    private readonly IQueueingAnalysisService _analysis;
    private readonly SimulationRunStatus _runStatus;

    public ObservableCollection<TheoryComparisonRow> TheoryRows { get; } = [];

    [ObservableProperty]
    private int _totalArrivals;

    [ObservableProperty]
    private int _completedCustomers;

    [ObservableProperty]
    private double _averageWaitingTime;

    [ObservableProperty]
    private double _averageTurnaroundTime;

    [ObservableProperty]
    private double _averageInterarrivalTime;

    [ObservableProperty]
    private double _timeWeightedAverageQueueLength;

    [ObservableProperty]
    private int _maxObservedQueueLength;

    [ObservableProperty]
    private ISeries[] _utilizationSeries = [];

    [ObservableProperty]
    private Axis[] _xAxes = [new Axis { Name = "Server" }];

    [ObservableProperty]
    private Axis[] _yAxes = [new Axis { Name = "Utilization", MinLimit = 0, MaxLimit = 1 }];

    [ObservableProperty] private ISeries[] _waitingSeries = [];
    [ObservableProperty] private Axis[] _waitingXAxes = [new Axis { Name = "Customer ID (arrival order)" }];
    [ObservableProperty] private Axis[] _waitingYAxes = [new Axis { Name = "Waiting time (simulation time units)", MinLimit = 0 }];
    [ObservableProperty] private ISeries[] _arrivalSeries = [];
    [ObservableProperty] private Axis[] _arrivalXAxes = [new Axis { Name = "Arrival timestamp (simulation time units)" }];
    [ObservableProperty] private Axis[] _arrivalYAxes = [new Axis { Name = "Interarrival duration (simulation time units)", MinLimit = 0 }];
    [ObservableProperty] private ISeries[] _turnaroundSeries = [];
    [ObservableProperty] private Axis[] _turnaroundXAxes = [new Axis { Name = "Customer ID (arrival order)" }];
    [ObservableProperty] private Axis[] _turnaroundYAxes = [new Axis { Name = "Turnaround (simulation time units)", MinLimit = 0 }];
    [ObservableProperty] private ISeries[] _queueSeries = [];
    [ObservableProperty] private Axis[] _queueXAxes = [new Axis { Name = "Simulation time (units)", MinLimit = 0 }];
    [ObservableProperty] private Axis[] _queueYAxes = [new Axis { Name = "Waiting customers", MinLimit = 0 }];
    [ObservableProperty] private ISeries[] _priorityWaitingSeries = [];
    [ObservableProperty] private Axis[] _priorityWaitingXAxes = [new Axis { Name = "Priority (higher priority first)" }];
    [ObservableProperty] private Axis[] _priorityWaitingYAxes = [new Axis { Name = "Wait time (time units)", MinLimit = 0 }];
    [ObservableProperty] private ISeries[] _priorityTurnaroundSeries = [];
    [ObservableProperty] private Axis[] _priorityTurnaroundXAxes = [new Axis { Name = "Priority (higher priority first)" }];
    [ObservableProperty] private Axis[] _priorityTurnaroundYAxes = [new Axis { Name = "Turnaround (time units)", MinLimit = 0 }];
    [ObservableProperty] private IReadOnlyList<GanttLaneData> _ganttLanes = [];
    [ObservableProperty] private bool _priorityGraphsApplicable;
    [ObservableProperty] private double _observationHorizon;
    [ObservableProperty] private string _cohortDescription = "No completed customers yet.";
    [ObservableProperty] private string _arrivalDescription = "The first arrival has no preceding interarrival duration.";
    [ObservableProperty] private string _queueAreaDescription = "Queue area: 0 customer-time units.";
    [ObservableProperty] private string _priorityDescription = "Priority graphs apply only to preemptive-priority simulations.";
    [ObservableProperty] private string _analysisSummary = "No analysis is available before initialization.";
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
        WaitingYAxes = [new Axis { Name = $"Waiting ({TimeUnitLabel})", MinLimit = 0 }];
        ArrivalXAxes = [new Axis { Name = $"Arrival timestamp ({TimeUnitLabel})", MinLimit = 0 }];
        ArrivalYAxes = [new Axis { Name = $"Interarrival ({TimeUnitLabel})", MinLimit = 0 }];
        TurnaroundYAxes = [new Axis { Name = $"Turnaround ({TimeUnitLabel})", MinLimit = 0 }];
        QueueXAxes = [new Axis { Name = $"Simulation time ({TimeUnitLabel})", MinLimit = 0 }];
        PriorityWaitingYAxes = [new Axis { Name = $"Wait ({TimeUnitLabel})", MinLimit = 0 }];
        PriorityTurnaroundYAxes = [new Axis { Name = $"Turnaround ({TimeUnitLabel})", MinLimit = 0 }];
        CohortDescription = $"Waiting and turnaround values show the completed-customer cohort ({data.CompletedCustomerCount} customers). Unfinished customer values are unavailable.";
        ArrivalDescription = "X: actual arrival time; Y: recorded gap from the previous arrival. The first arrival has no interarrival value; tied arrivals retain zero gaps.";
        QueueAreaDescription = $"Queue area: {data.QueueArea:F4} customer-{TimeUnitLabel} (statistics reference: {stats.TimeWeightedAverageQueueLength * stats.TotalSimulationTime:F4}).";
        PriorityDescription = data.PriorityGraphsApplicable
            ? "Completed-customer class means. " + string.Join("; ", data.AverageWaitingByPriority
                .Where(point => !point.AverageValue.HasValue)
                .Select(point => $"Priority {point.Priority}: no completed customers (0/{stats.PriorityStatistics.First(item => item.Priority == point.Priority).AdmittedCustomers})"))
            : "Not applicable to ordinary FCFS runs.";

        if (stats.ServerUtilizations.Count > 0)
        {
            double[] values = stats.ServerUtilizations
                .OrderBy(kvp => kvp.Key)
                .Select(kvp => kvp.Value)
                .ToArray();

            string[] labels = stats.ServerUtilizations
                .OrderBy(kvp => kvp.Key)
                .Select(kvp => $"S{kvp.Key}")
                .ToArray();

            XAxes = [new Axis { Name = "Server", Labels = labels }];
            UtilizationSeries =
            [
                new ColumnSeries<double>
                {
                    Name = "Server Utilization",
                    Values = values
                }
            ];
        }
        else
        {
            UtilizationSeries = [];
        }

        WaitingSeries = [new ScatterSeries<ObservablePoint>
        {
            Name = "Completed-customer total waiting",
            Values = data.WaitingTime.Where(point => point.Value.HasValue)
                .Select(point => new ObservablePoint(point.CustomerId, point.Value!.Value)).ToArray(),
            GeometrySize = 5
        }];
        ArrivalSeries = [new ScatterSeries<ObservablePoint>
        {
            Name = "Recorded interarrival duration",
            Values = data.Arrivals.Where(point => point.InterarrivalTime.HasValue)
                .Select(point => new ObservablePoint(point.ArrivalTime, point.InterarrivalTime!.Value)).ToArray(),
            GeometrySize = 7
        }];
        TurnaroundSeries = [new ScatterSeries<ObservablePoint>
        {
            Name = "Completed-customer turnaround",
            Values = data.TurnaroundTime.Where(point => point.Value.HasValue)
                .Select(point => new ObservablePoint(point.CustomerId, point.Value!.Value)).ToArray(),
            GeometrySize = 5
        }];
        QueueSeries = [new StepLineSeries<ObservablePoint>
        {
            Name = "Waiting queue length (exact event steps)",
            Values = data.QueueLength.SelectMany(interval => new[]
            {
                new ObservablePoint(interval.StartTime, interval.QueueLength),
                new ObservablePoint(interval.EndTime, interval.QueueLength)
            }).ToArray(),
            GeometrySize = 0
        }];

        PriorityWaitingSeries = BuildPrioritySeries(data.AverageWaitingByPriority, "Mean total waiting");
        PriorityTurnaroundSeries = BuildPrioritySeries(data.AverageTurnaroundByPriority, "Mean turnaround");
        PriorityWaitingXAxes = [BuildPriorityAxis(data.AverageWaitingByPriority)];
        PriorityTurnaroundXAxes = [BuildPriorityAxis(data.AverageTurnaroundByPriority)];
    }

    private static Axis BuildPriorityAxis(IReadOnlyList<PriorityMetricPoint> points) => new()
    {
        Name = "Priority (higher priority first)",
        Labels = points.Where(point => point.AverageValue.HasValue).OrderBy(point => point.Priority)
            .Select(point => $"P{point.Priority} (n={point.CompletedCustomers})").ToArray()
    };

    private static ISeries[] BuildPrioritySeries(IReadOnlyList<PriorityMetricPoint> points, string name) =>
    [
        new ColumnSeries<double>
        {
            Name = name,
            Values = points.OrderBy(point => point.Priority).Select(point => point.AverageValue)
                .Where(value => value.HasValue).Select(value => value!.Value).ToArray()
        }
    ];

    private void RefreshTheory(SimulationStatistics statistics, SimulationConfiguration? configuration)
    {
        TheoryRows.Clear();
        if (configuration is null)
        {
            AnalysisSummary = "Initialize a simulation to calculate theoretical reference values.";
            AnalysisAssumptions = string.Empty;
            return;
        }
        if (configuration.ManualCustomers is not null)
        {
            AnalysisSummary = "Unavailable for manual customer datasets: a finite supplied arrival/service list does not define the configured stochastic steady-state process.";
            AnalysisAssumptions = "The displayed simulation values remain actual. No theoretical values are inferred from the distribution fields.";
            return;
        }

        try
        {
            QueueingAnalysisResult analysis = _analysis.Analyze(configuration);
            SimulationTheoryComparison comparison = _analysis.Compare(statistics, analysis);
            AnalysisSummary = $"{analysis.ModelType} | {analysis.Discipline} | {analysis.MethodName} | Stability: {analysis.Stability}. " +
                $"Effective moments: E[A]={Value(analysis.MeanInterarrivalTime)}; Var(A)={Value(analysis.ArrivalVariance)}; " +
                $"E[S]={Value(analysis.MeanServiceTime)}; Var(S)={Value(analysis.ServiceVariance)}; rho={Value(analysis.TrafficIntensity)}. " +
                "Time values use the configured simulation unit.";
            AnalysisAssumptions = string.Join(Environment.NewLine, analysis.AssumptionsAndLimitations.Select(text => "- " + text));
            foreach (AnalysisMetricComparison row in comparison.Metrics)
            {
                TheoryRows.Add(new TheoryComparisonRow(
                    row.MetricName,
                    Value(row.ActualValue),
                    row.ReferenceValue.HasValue ? Value(row.ReferenceValue) : row.ReferenceStatus == AnalysisValueStatus.NoFiniteSteadyState
                        ? "No finite steady state" : "Unavailable",
                    row.ReferenceStatus.ToString(),
                    Value(row.SignedDifference),
                    Value(row.AbsoluteDifference),
                    row.AbsolutePercentageError.HasValue ? Value(row.AbsolutePercentageError) + "%" : "Unavailable",
                    row.ObservationDefinition,
                    row.Limitation ?? string.Empty));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            AnalysisSummary = $"Theoretical analysis unavailable: {ex.Message}";
            AnalysisAssumptions = "Observed simulation results are still available and are not changed.";
        }
    }

    private static string Value(double? value) => value.HasValue
        ? value.Value.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)
        : "Unavailable";

    private static string Value(QueueingAnalysisMetric metric) => Value(metric.Value);
}

