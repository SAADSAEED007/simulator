using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using Microsoft.Win32;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class GoodnessOfFitViewModel : ObservableObject
{
    private readonly IGoodnessOfFitService _service;
    private readonly IKolmogorovSmirnovTestService _ksService;
    private readonly IDistributionCdfService _cdf;
    private readonly ISimulationEngine _engine;
    private readonly GoodnessOfFitCsvExportService _csv;
    private readonly SimulationRunStatus _runStatus;

    public IReadOnlyList<GoodnessOfFitDistributionOption> Distributions { get; } =
    [
        new(GoodnessOfFitDistributionType.Categorical, "Categorical (fixed probabilities)"),
        new(GoodnessOfFitDistributionType.Poisson, "Poisson (discrete counts)"),
        new(GoodnessOfFitDistributionType.Exponential, "Exponential"),
        new(GoodnessOfFitDistributionType.Uniform, "Uniform"),
        new(GoodnessOfFitDistributionType.Normal, "Normal (untruncated)"),
        new(GoodnessOfFitDistributionType.PositiveTruncatedNormal, "Positive-truncated Normal (simulator)"),
        new(GoodnessOfFitDistributionType.Gamma, "Gamma"),
        new(GoodnessOfFitDistributionType.Erlang, "Erlang"),
        new(GoodnessOfFitDistributionType.Deterministic, "Deterministic (not classically applicable)"),
        new(GoodnessOfFitDistributionType.Empirical, "Empirical (not classically applicable)")
    ];
    public IReadOnlyList<GoodnessOfFitParameterMode> ParameterModes { get; } = Enum.GetValues<GoodnessOfFitParameterMode>();
    public IReadOnlyList<GoodnessOfFitTestOption> TestModes { get; } =
    [
        new(GoodnessOfFitTestMode.ChiSquare, "Chi-square goodness-of-fit"),
        new(GoodnessOfFitTestMode.KolmogorovSmirnov, "Kolmogorov–Smirnov (continuous raw data)")
    ];
    public IReadOnlyList<GoodnessOfFitInputOption> InputModes { get; } =
    [
        new(GoodnessOfFitInputMode.RawObservations, "Manual raw observations"),
        new(GoodnessOfFitInputMode.ObservedFrequencyTable, "Observed frequency table"),
        new(GoodnessOfFitInputMode.IndependentlyGenerated, "Generate independent reference sample"),
        new(GoodnessOfFitInputMode.SimulationServiceSamples, "Current run: service requirements"),
        new(GoodnessOfFitInputMode.SimulationInterarrivalSamples, "Current run: interarrival intervals")
    ];

    [ObservableProperty] private GoodnessOfFitDistributionOption _selectedDistribution = new(GoodnessOfFitDistributionType.Categorical, "Categorical (fixed probabilities)");
    [ObservableProperty] private GoodnessOfFitTestOption _selectedTestMode = new(GoodnessOfFitTestMode.ChiSquare, "Chi-square goodness-of-fit");
    [ObservableProperty] private GoodnessOfFitParameterMode _parameterMode;
    [ObservableProperty] private GoodnessOfFitInputOption _selectedInputMode = new(GoodnessOfFitInputMode.ObservedFrequencyTable, "Observed frequency table");
    [ObservableProperty] private string _observationsText = string.Empty;
    [ObservableProperty] private string _frequenciesText = "18,22,20,16,24";
    [ObservableProperty] private string _boundariesText = "1,2,3,4";
    [ObservableProperty] private bool _automaticBins = true;
    [ObservableProperty] private string _rateText = "1";
    [ObservableProperty] private string _meanText = "1";
    [ObservableProperty] private string _standardDeviationText = "1";
    [ObservableProperty] private string _minimumText = "0";
    [ObservableProperty] private string _maximumText = "1";
    [ObservableProperty] private string _shapeText = "2";
    [ObservableProperty] private string _scaleText = "1";
    [ObservableProperty] private string _poissonMeanText = "2";
    [ObservableProperty] private string _categoryProbabilitiesText = "0.2,0.2,0.2,0.2,0.2";
    [ObservableProperty] private string _erlangShapeText = "2";
    [ObservableProperty] private string _alphaText = "0.05";
    [ObservableProperty] private string _minimumExpectedText = "5";
    [ObservableProperty] private string _sampleSizeText = "500";
    [ObservableProperty] private string _seedText = "42011";
    [ObservableProperty] private string _bootstrapReplicationsText = "999";
    [ObservableProperty] private string _bootstrapSeedText = "92117";
    [ObservableProperty] private string _statusMessage = "Enter observations or select a sample source, distribution, and bin rule.";
    [ObservableProperty] private GoodnessOfFitTestResult? _result;
    [ObservableProperty] private KolmogorovSmirnovTestResult? _ksResult;
    [ObservableProperty] private ISeries[] _frequencySeries = [];
    [ObservableProperty] private Axis[] _frequencyXAxes = [new Axis { Name = "Category" }];
    [ObservableProperty] private Axis[] _frequencyYAxes = [new Axis { Name = "Frequency" }];
    [ObservableProperty] private ISeries[] _ksSeries = [];
    [ObservableProperty] private Axis[] _ksXAxes = [new Axis { Name = "Observation value" }];
    [ObservableProperty] private Axis[] _ksYAxes = [new Axis { Name = "Cumulative probability", MinLimit = 0, MaxLimit = 1 }];
    [ObservableProperty] private IReadOnlyList<KolmogorovSmirnovDisplayPoint> _ksCalculationRows = [];

    public GoodnessOfFitViewModel(IGoodnessOfFitService service, IKolmogorovSmirnovTestService ksService,
        IDistributionCdfService cdf, ISimulationEngine engine, GoodnessOfFitCsvExportService csv,
        SimulationRunStatus? runStatus = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _ksService = ksService ?? throw new ArgumentNullException(nameof(ksService));
        _cdf = cdf ?? throw new ArgumentNullException(nameof(cdf));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _runStatus = runStatus ?? new SimulationRunStatus();
    }

    public bool IsRawInput => SelectedInputMode.Mode is GoodnessOfFitInputMode.RawObservations or GoodnessOfFitInputMode.SimulationServiceSamples or GoodnessOfFitInputMode.SimulationInterarrivalSamples;
    public bool IsFrequencyInput => SelectedInputMode.Mode == GoodnessOfFitInputMode.ObservedFrequencyTable;
    public bool IsGeneratedInput => SelectedInputMode.Mode == GoodnessOfFitInputMode.IndependentlyGenerated;
    public bool IsPoisson => SelectedDistribution.Type == GoodnessOfFitDistributionType.Poisson;
    public bool HasResult => Result is not null;
    public bool HasChiSquareResult => Result is not null;
    public bool HasKsResult => KsResult is not null;
    public bool HasKsPoints => KsResult is { Points.Count: > 0 };
    public bool HasBootstrapCalibration => KsResult?.BootstrapReplications is not null;

    partial void OnSelectedInputModeChanged(GoodnessOfFitInputOption value)
    {
        OnPropertyChanged(nameof(IsRawInput)); OnPropertyChanged(nameof(IsFrequencyInput)); OnPropertyChanged(nameof(IsGeneratedInput));
    }
    partial void OnSelectedDistributionChanged(GoodnessOfFitDistributionOption value) => OnPropertyChanged(nameof(IsPoisson));

    [RelayCommand]
    private void Calculate()
    {
        try
        {
            Result = null;
            KsResult = null;
            GoodnessOfFitDistribution distribution = BuildDistribution();
            double alpha = ParseDouble(AlphaText, "significance level");
            double minimum = ParseDouble(MinimumExpectedText, "minimum expected frequency");
            double[] observations = SelectedInputMode.Mode switch
            {
                GoodnessOfFitInputMode.RawObservations => ParseList(ObservationsText, "observations"),
                GoodnessOfFitInputMode.SimulationServiceSamples => ReadSimulationServices(),
                GoodnessOfFitInputMode.SimulationInterarrivalSamples => ReadSimulationInterarrivals(),
                _ => []
            };
            ObservedFrequencyBin[] frequencyBins = SelectedInputMode.Mode == GoodnessOfFitInputMode.ObservedFrequencyTable
                ? BuildFrequencyTable(distribution)
                : [];
            if (SelectedTestMode.Mode == GoodnessOfFitTestMode.KolmogorovSmirnov)
            {
                KsResult = _ksService.TestAsync(new KolmogorovSmirnovTestRequest
                {
                    Distribution = distribution,
                    ParameterMode = ParameterMode,
                    InputMode = SelectedInputMode.Mode,
                    Observations = Array.AsReadOnly(observations),
                    SignificanceLevel = alpha,
                    GeneratedSampleSize = ParseInt(SampleSizeText, "sample size"),
                    RandomSeed = ParseInt(SeedText, "random seed"),
                    BootstrapReplications = ParseInt(BootstrapReplicationsText, "bootstrap replications"),
                    BootstrapSeed = ParseInt(BootstrapSeedText, "bootstrap seed")
                }).GetAwaiter().GetResult();
                StatusMessage = $"N={KsResult.SampleSize}; validity={KsResult.Validity}. {KsResult.Decision}";
                FrequencySeries = [];
                RefreshKsVisuals();
            }
            else
            {
                Result = _service.Test(new GoodnessOfFitTestRequest
                {
                    Distribution = distribution,
                    ParameterMode = ParameterMode,
                    InputMode = SelectedInputMode.Mode,
                    Observations = Array.AsReadOnly(observations),
                    FrequencyBins = Array.AsReadOnly(frequencyBins),
                    AutomaticBins = AutomaticBins,
                    CustomBoundaries = AutomaticBins ? [] : ParseList(BoundariesText, "bin boundaries"),
                    SignificanceLevel = alpha,
                    MinimumExpectedFrequency = minimum,
                    GeneratedSampleSize = ParseInt(SampleSizeText, "sample size"),
                    RandomSeed = ParseInt(SeedText, "random seed")
                });
                StatusMessage = $"N={Result.SampleSize}; validity={Result.Validity}. {Result.Decision}";
                RefreshChart();
            }
            OnPropertyChanged(nameof(HasResult));
            OnPropertyChanged(nameof(HasChiSquareResult));
            OnPropertyChanged(nameof(HasKsResult));
            OnPropertyChanged(nameof(HasKsPoints));
            OnPropertyChanged(nameof(HasBootstrapCalibration));
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or NotSupportedException or InvalidOperationException or ArithmeticException)
        {
            Result = null;
            KsResult = null;
            OnPropertyChanged(nameof(HasResult));
            OnPropertyChanged(nameof(HasChiSquareResult));
            OnPropertyChanged(nameof(HasKsResult));
            OnPropertyChanged(nameof(HasKsPoints));
            OnPropertyChanged(nameof(HasBootstrapCalibration));
            FrequencySeries = [];
            KsSeries = [];
            KsCalculationRows = [];
            StatusMessage = $"Input or test validation failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ImportCsv()
    {
        var dialog = new OpenFileDialog { Filter = "CSV files (*.csv)|*.csv|Text files (*.txt)|*.txt|All files (*.*)|*.*", Title = "Import raw observations" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            ObservationsText = string.Join(",", File.ReadAllText(dialog.FileName)
                .Split([',', ';', '\r', '\n', '\t', ' '], StringSplitOptions.RemoveEmptyEntries));
            SelectedInputMode = InputModes.Single(x => x.Mode == GoodnessOfFitInputMode.RawObservations);
            StatusMessage = $"Imported raw observation values from {Path.GetFileName(dialog.FileName)}. Verify that the file contains durations/count observations, not cumulative arrival timestamps.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"CSV import failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ExportCsv()
    {
        if (Result is null && KsResult is null)
        {
            StatusMessage = "Calculate a test before exporting.";
            return;
        }
        bool exportKs = KsResult is not null;
        var dialog = new SaveFileDialog
        {
            Title = exportKs ? "Export Kolmogorov–Smirnov calculation" : "Export chi-square goodness-of-fit calculation",
            FileName = exportKs ? "kolmogorov-smirnov-test.csv" : "chi-square-goodness-of-fit.csv",
            Filter = "CSV files (*.csv)|*.csv"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            if (exportKs) _csv.Export(dialog.FileName, KsResult!);
            else _csv.Export(dialog.FileName, Result!);
            StatusMessage = $"Exported detailed {(exportKs ? "KS calculations" : "chi-square bins")} and test summary to {dialog.FileName}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { StatusMessage = $"CSV export failed: {ex.Message}"; }
    }

    [RelayCommand]
    private void Clear()
    {
        ObservationsText = string.Empty; Result = null; KsResult = null; FrequencySeries = []; KsSeries = []; KsCalculationRows = [];
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(HasChiSquareResult));
        OnPropertyChanged(nameof(HasKsResult));
        OnPropertyChanged(nameof(HasKsPoints));
        OnPropertyChanged(nameof(HasBootstrapCalibration));
        StatusMessage = "Inputs cleared. Select or enter a sample before calculating.";
    }

    private GoodnessOfFitDistribution BuildDistribution() => SelectedDistribution.Type switch
    {
        GoodnessOfFitDistributionType.Categorical => new(SelectedDistribution.Type,
            CategoryProbabilities: ParseList(CategoryProbabilitiesText, "category probabilities")),
        GoodnessOfFitDistributionType.Poisson => new(SelectedDistribution.Type, PoissonMean: ParseDouble(PoissonMeanText, "Poisson mean")),
        GoodnessOfFitDistributionType.Exponential => new(SelectedDistribution.Type, Rate: ParseDouble(RateText, "rate")),
        GoodnessOfFitDistributionType.Uniform => new(SelectedDistribution.Type, Minimum: ParseDouble(MinimumText, "minimum"), Maximum: ParseDouble(MaximumText, "maximum")),
        GoodnessOfFitDistributionType.Normal or GoodnessOfFitDistributionType.PositiveTruncatedNormal => new(SelectedDistribution.Type,
            Mean: ParseDouble(MeanText, "mean"), StandardDeviation: ParseDouble(StandardDeviationText, "standard deviation")),
        GoodnessOfFitDistributionType.Gamma => new(SelectedDistribution.Type, Shape: ParseDouble(ShapeText, "gamma shape"), Scale: ParseDouble(ScaleText, "gamma scale")),
        GoodnessOfFitDistributionType.Erlang => new(SelectedDistribution.Type, Rate: ParseDouble(RateText, "rate"), ErlangShape: ParseInt(ErlangShapeText, "Erlang shape")),
        _ => new(SelectedDistribution.Type)
    };

    private ObservedFrequencyBin[] BuildFrequencyTable(GoodnessOfFitDistribution distribution)
    {
        long[] frequencies = ParseList(FrequenciesText, "observed frequencies").Select(value =>
        {
            if (value < 0 || value != Math.Truncate(value) || value > long.MaxValue) throw new FormatException("Frequencies must be non-negative whole numbers.");
            return (long)value;
        }).ToArray();
        if (distribution.Type == GoodnessOfFitDistributionType.Poisson)
            return frequencies.Select((count, index) => new ObservedFrequencyBin(
                index == frequencies.Length - 1
                    ? new GoodnessOfFitBinSpec($">={index}", index, null, IsUpperTail: true)
                    : new GoodnessOfFitBinSpec(index.ToString(CultureInfo.InvariantCulture), index, index + 1, index), count)).ToArray();
        if (distribution.Type == GoodnessOfFitDistributionType.Categorical)
        {
            if (frequencies.Length != distribution.CategoryProbabilities!.Count)
                throw new ArgumentException("Provide exactly one frequency for each categorical probability.");
            return frequencies.Select((count, index) => new ObservedFrequencyBin(
                new GoodnessOfFitBinSpec($"Category {index}", index, index + 1, index,
                    SuppliedProbability: distribution.CategoryProbabilities[index]), count)).ToArray();
        }

        if (AutomaticBins) throw new ArgumentException("Observed frequency tables require explicit bin boundaries; turn off automatic bins.");
        double[] cuts = ParseList(BoundariesText, "bin boundaries");
        if (frequencies.Length != cuts.Length + 1)
            throw new ArgumentException($"Continuous frequency input needs one more frequency than cut boundaries ({cuts.Length + 1} expected). For automatic bins, enter one frequency per automatically defined interval is not supported; provide boundaries.");
        var bins = new List<ObservedFrequencyBin>
        {
            new(new GoodnessOfFitBinSpec($"(-∞, {cuts[0]:G6})", null, cuts[0]), frequencies[0])
        };
        for (int i = 0; i < cuts.Length - 1; i++)
            bins.Add(new(new GoodnessOfFitBinSpec($"[{cuts[i]:G6}, {cuts[i + 1]:G6})", cuts[i], cuts[i + 1]), frequencies[i + 1]));
        bins.Add(new(new GoodnessOfFitBinSpec($"[{cuts[^1]:G6}, +∞)", cuts[^1], null, IsUpperTail: true), frequencies[^1]));
        return bins.ToArray();
    }

    private double[] ReadSimulationServices()
    {
        EnsureRun();
        double[] values;
        lock (_runStatus.SyncRoot)
            values = _engine.GetSnapshot().CustomerResults.Select(customer => customer.RequiredServiceDuration).ToArray();
        if (values.Length == 0) throw new InvalidOperationException("The current run contains no admitted customers.");
        return values;
    }

    private double[] ReadSimulationInterarrivals()
    {
        EnsureRun();
        double[] values;
        lock (_runStatus.SyncRoot)
            values = _engine.GetSnapshot().CustomerResults.Where(customer => customer.InterarrivalTime.HasValue)
                .Select(customer => customer.InterarrivalTime!.Value).ToArray();
        if (values.Length == 0) throw new InvalidOperationException("The current run has no observed successive interarrival intervals; cumulative arrival timestamps are not substituted.");
        return values;
    }

    private void EnsureRun()
    {
        bool configured;
        lock (_runStatus.SyncRoot) configured = _engine.Configuration is not null;
        if (!configured) throw new InvalidOperationException("Initialize and run a simulation before selecting its samples.");
    }

    private void RefreshChart()
    {
        if (Result is null) { FrequencySeries = []; return; }
        FrequencyXAxes = [new Axis { Name = "Category / interval", Labels = Result.Bins.Select(row => row.Category).ToArray() }];
        FrequencyYAxes = [new Axis { Name = "Frequency", MinLimit = 0 }];
        FrequencySeries =
        [
            new ColumnSeries<double> { Name = "Observed", Values = Result.Bins.Select(row => (double)row.ObservedFrequency).ToArray() },
            new ColumnSeries<double> { Name = "Expected", Values = Result.Bins.Select(row => row.ExpectedFrequency).ToArray() }
        ];
    }

    private void RefreshKsVisuals()
    {
        if (KsResult is not { Points.Count: > 0 } result)
        {
            KsSeries = [];
            KsCalculationRows = [];
            return;
        }

        KsCalculationRows = result.Points.Select(point => new KolmogorovSmirnovDisplayPoint(
            point, IsMaximum(point.DPlusContribution, result.DPlus), IsMaximum(point.DMinusContribution, result.DMinus))).ToArray();

        double minimum = result.Points[0].SortedObservation;
        double maximum = result.Points[^1].SortedObservation;
        double spread = maximum - minimum;
        double padding = spread > 0 ? spread * .05 : Math.Max(1, Math.Abs(minimum)) * .05;
        double plotMinimum = minimum - padding;
        double plotMaximum = maximum + padding;
        const int curveSegments = 100;
        ObservablePoint[] theoretical = Enumerable.Range(0, curveSegments + 1).Select(index =>
        {
            double x = plotMinimum + (plotMaximum - plotMinimum) * index / curveSegments;
            return new ObservablePoint(x, _cdf.CumulativeProbability(result.Distribution, x));
        }).ToArray();

        var empirical = new List<ObservablePoint> { new(plotMinimum, 0) };
        foreach (KolmogorovSmirnovPointResult point in result.Points)
            empirical.Add(new ObservablePoint(point.SortedObservation, point.UpperEmpiricalCdf));
        empirical.Add(new ObservablePoint(plotMaximum, 1));

        KolmogorovSmirnovPointResult plusMaximum = result.Points.First(point => IsMaximum(point.DPlusContribution, result.DPlus));
        KolmogorovSmirnovPointResult minusMaximum = result.Points.First(point => IsMaximum(point.DMinusContribution, result.DMinus));

        KsXAxes = [new Axis { Name = "Observation value", MinLimit = plotMinimum, MaxLimit = plotMaximum }];
        KsYAxes = [new Axis { Name = "Cumulative probability", MinLimit = 0, MaxLimit = 1 }];
        KsSeries =
        [
            new LineSeries<ObservablePoint>
            {
                Name = "Theoretical CDF F(x)", Values = theoretical, GeometrySize = 0, LineSmoothness = 0, Fill = null
            },
            new StepLineSeries<ObservablePoint>
            {
                Name = "Empirical CDF Fₙ(x)", Values = empirical, GeometrySize = 0, Fill = null
            },
            new LineSeries<ObservablePoint>
            {
                Name = "D+ maximum", Values = [
                    new ObservablePoint(plusMaximum.SortedObservation, plusMaximum.TheoreticalCdf),
                    new ObservablePoint(plusMaximum.SortedObservation, plusMaximum.UpperEmpiricalCdf)],
                GeometrySize = 0, LineSmoothness = 0, Fill = null
            },
            new LineSeries<ObservablePoint>
            {
                Name = "D− maximum", Values = [
                    new ObservablePoint(minusMaximum.SortedObservation, minusMaximum.LowerEmpiricalCdf),
                    new ObservablePoint(minusMaximum.SortedObservation, minusMaximum.TheoreticalCdf)],
                GeometrySize = 0, LineSmoothness = 0, Fill = null
            }
        ];
    }

    private static bool IsMaximum(double contribution, double maximum) =>
        Math.Abs(contribution - maximum) <= Math.Max(1e-14, Math.Abs(maximum) * 1e-12);

    private static double[] ParseList(string text, string label)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        return text.Split([',', ';', '\r', '\n', '\t', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
    }
    private static double ParseDouble(string text, string label) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    private static int ParseInt(string text, string label) => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
}

public sealed record GoodnessOfFitDistributionOption(GoodnessOfFitDistributionType Type, string Name);
public sealed record GoodnessOfFitInputOption(GoodnessOfFitInputMode Mode, string Name);
public sealed record GoodnessOfFitTestOption(GoodnessOfFitTestMode Mode, string Name);
public sealed record KolmogorovSmirnovDisplayPoint(KolmogorovSmirnovPointResult Point,
    bool IsDPlusMaximum, bool IsDMinusMaximum);
public enum GoodnessOfFitTestMode { ChiSquare, KolmogorovSmirnov }
