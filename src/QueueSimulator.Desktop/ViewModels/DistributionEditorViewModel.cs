using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class DistributionEditorViewModel : ObservableObject
{
    private HashSet<DistributionType> _allowed = [DistributionType.Exponential];

    public IReadOnlyList<DistributionType> AvailableDistributions { get; private set; } =
        Enum.GetValues<DistributionType>().Where(type => type != DistributionType.General).ToArray();
    public IReadOnlyList<DistributionDisplayOption> DistributionOptions { get; private set; } = [];

    public string EditorTitle { get; }
    public bool IsArrivalDistribution { get; }
    public string TimeUnitLabel { get; private set; } = "minutes";
    public string TimeUnitPerLabel => TimeUnitLabel.EndsWith('s') ? TimeUnitLabel[..^1] : TimeUnitLabel;
    public string ExponentialRateLabel => IsArrivalDistribution
        ? $"Arrival rate λ (per {TimeUnitPerLabel})" : $"Service rate μ (per {TimeUnitPerLabel})";
    public string MeanInputLabel => IsArrivalDistribution ? "Mean interarrival time" : "Mean service time";
    public string PoissonLambdaLabel => "Mean discrete interval count (λ)";
    public string PoissonTimeStepDescription => $"One step = {PoissonTimeStep:G6} {TimeUnitLabel}; zero arrival gaps are allowed.";
    public string TimeUnitDescription => DistributionType == DistributionType.Poisson
        ? $"Discrete intervals are measured in {TimeUnitLabel}."
        : $"Times are in {TimeUnitLabel}; rates are per {TimeUnitPerLabel}.";
    private string ParameterName => IsArrivalDistribution ? "Mean interarrival time" : "Mean service time";
    private string RateParameterName => IsArrivalDistribution ? "Arrival rate λ" : "Service rate μ";
    private string _exponentialMeanInputText = "1";
    private string _exponentialRateInputText = "1";
    private string _exponentialInputValidationMessage = string.Empty;
    private bool _synchronizingExponentialInputs;

    public string ExponentialMeanInputText
    {
        get => _exponentialMeanInputText;
        set
        {
            if (!SetProperty(ref _exponentialMeanInputText, value ?? string.Empty)) return;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double mean) ||
                !double.IsFinite(mean) || mean <= 0)
            {
                SetExponentialInputError($"{ParameterName} must be a finite number greater than zero.");
                return;
            }

            double rate = 1 / mean;
            if (!double.IsFinite(rate) || rate <= 0)
            {
                SetExponentialInputError($"{ParameterName} is outside the supported finite range.");
                return;
            }
            SetCanonicalRate(rate, updateMeanText: false);
        }
    }

    public string ExponentialRateInputText
    {
        get => _exponentialRateInputText;
        set
        {
            if (!SetProperty(ref _exponentialRateInputText, value ?? string.Empty)) return;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double rate) ||
                !double.IsFinite(rate) || rate <= 0)
            {
                SetExponentialInputError($"{RateParameterName} must be a finite number greater than zero.");
                return;
            }

            double mean = 1 / rate;
            if (!double.IsFinite(mean) || mean <= 0)
            {
                SetExponentialInputError($"{RateParameterName} is outside the supported finite range.");
                return;
            }
            SetCanonicalRate(rate, updateMeanText: true);
        }
    }

    public string ExponentialInputValidationMessage => _exponentialInputValidationMessage;
    public bool HasExponentialInputError => !string.IsNullOrEmpty(_exponentialInputValidationMessage);
    public string GuidanceText => DistributionType switch
    {
        DistributionType.Exponential => "Choose a positive mean or its equivalent positive rate.",
        DistributionType.Poisson => "Enter the mean discrete count per time step; zero arrival gaps may occur.",
        DistributionType.Deterministic => $"Enter a positive {MeanInputLabel.ToLowerInvariant()} in {TimeUnitLabel}.",
        DistributionType.Uniform => $"Enter bounds in {TimeUnitLabel}: 0 ≤ minimum < maximum.",
        DistributionType.Normal => $"Enter mean and standard deviation in {TimeUnitLabel}; generated durations are truncated above zero.",
        DistributionType.Gamma => $"Enter a positive mean in {TimeUnitLabel} and a positive variance in {TimeUnitLabel}².",
        DistributionType.Erlang => $"Enter a positive integer shape and positive phase rate per {TimeUnitPerLabel}.",
        DistributionType.Empirical => $"Enter positive observed durations in {TimeUnitLabel}, separated by commas.",
        _ => "Select a supported distribution."
    };

    public DistributionEditorViewModel(string editorTitle, double initialRate = 1, bool isArrivalDistribution = false)
    {
        EditorTitle = editorTitle;
        IsArrivalDistribution = isArrivalDistribution;
        SetAllowed(Enum.GetValues<DistributionType>().Where(type => type != DistributionType.General &&
            (isArrivalDistribution || type != DistributionType.Poisson)));
        Rate = initialRate;
        SetCanonicalRate(initialRate, updateMeanText: true);
    }

    [ObservableProperty] private DistributionType _distributionType = DistributionType.Exponential;
    [ObservableProperty] private double _rate = 1;
    [ObservableProperty] private double _poissonLambda = 1.8;
    [ObservableProperty] private double _poissonTimeStep = 1;
    [ObservableProperty] private bool _exponentialInputIsMean = true;
    [ObservableProperty] private double _mean = 1;
    [ObservableProperty] private double _standardDeviation = .1;
    [ObservableProperty] private double _variance = 1;
    [ObservableProperty] private double _minimum;
    [ObservableProperty] private double _maximum = 1;
    [ObservableProperty] private int _shape = 2;
    [ObservableProperty] private string _observationsText = "1, 2, 3";

    public bool IsExponential => DistributionType == DistributionType.Exponential;
    public bool IsPoisson => DistributionType == DistributionType.Poisson;
    public bool IsDeterministic => DistributionType == DistributionType.Deterministic;
    public bool IsUniform => DistributionType == DistributionType.Uniform;
    public bool IsNormal => DistributionType == DistributionType.Normal;
    public bool IsGamma => DistributionType == DistributionType.Gamma;
    public bool IsErlang => DistributionType == DistributionType.Erlang;
    public bool IsEmpirical => DistributionType == DistributionType.Empirical;
    public bool ExponentialInputIsRate { get => !ExponentialInputIsMean; set => ExponentialInputIsMean = !value; }
    public double ExponentialMean
    {
        get => Rate > 0 ? 1 / Rate : double.NaN;
        set
        {
            ExponentialMeanInputText = value.ToString("G", CultureInfo.InvariantCulture);
        }
    }
    public string ExponentialRateDescription
    {
        get
        {
            if (HasExponentialInputError)
                return ExponentialInputIsMean ? "Equivalent rate: unavailable." : "Equivalent mean: unavailable.";
            if (Rate <= 0 || !double.IsFinite(Rate))
                return "Equivalent value: unavailable.";
            return ExponentialInputIsMean
                ? $"Equivalent rate: {(IsArrivalDistribution ? "λ" : "μ")} = {Rate:G6} per {TimeUnitPerLabel}"
                : $"Equivalent mean: {1 / Rate:G6} {TimeUnitLabel}";
        }
    }

    partial void OnRateChanged(double value)
    {
        if (!_synchronizingExponentialInputs)
        {
            if (double.IsFinite(value) && value > 0) SetCanonicalRate(value, updateMeanText: true, updateRate: false);
            else SetExponentialInputError($"{RateParameterName} must be a finite number greater than zero.");
        }
        OnPropertyChanged(nameof(ExponentialMean));
        OnPropertyChanged(nameof(ExponentialRateDescription));
    }
    partial void OnExponentialInputIsMeanChanged(bool value)
    {
        OnPropertyChanged(nameof(ExponentialInputIsRate));
        OnPropertyChanged(nameof(ExponentialRateDescription));
    }

    partial void OnDistributionTypeChanged(DistributionType value)
    {
        OnPropertyChanged(nameof(IsExponential));
        OnPropertyChanged(nameof(IsPoisson));
        OnPropertyChanged(nameof(IsDeterministic));
        OnPropertyChanged(nameof(IsUniform));
        OnPropertyChanged(nameof(IsNormal));
        OnPropertyChanged(nameof(IsGamma));
        OnPropertyChanged(nameof(IsErlang));
        OnPropertyChanged(nameof(IsEmpirical));
        OnPropertyChanged(nameof(GuidanceText));
        OnPropertyChanged(nameof(TimeUnitDescription));
    }

    partial void OnPoissonTimeStepChanged(double value)
    {
        OnPropertyChanged(nameof(PoissonTimeStepDescription));
        OnPropertyChanged(nameof(TimeUnitDescription));
    }

    public bool SetAllowed(IEnumerable<DistributionType> types)
    {
        _allowed = types.ToHashSet();
        if (_allowed.Count == 0)
            throw new ArgumentException("At least one distribution must be allowed.", nameof(types));

        bool selectionAdjusted = !_allowed.Contains(DistributionType);
        if (selectionAdjusted)
        {
            DistributionType = _allowed.Contains(DistributionType.Exponential)
                ? DistributionType.Exponential
                : _allowed.OrderBy(type => type).First();
        }

        AvailableDistributions = Enum.GetValues<DistributionType>()
            .Where(type => type != DistributionType.General && _allowed.Contains(type)).ToArray();
        DistributionOptions = AvailableDistributions.Select(type => new DistributionDisplayOption(type,
            type switch
            {
                DistributionType.Exponential when IsArrivalDistribution => "Exponential (Poisson arrivals)",
                DistributionType.Poisson => "Poisson (discrete interarrival)",
                _ => type.ToString()
            })).ToArray();
        OnPropertyChanged(nameof(AvailableDistributions));
        OnPropertyChanged(nameof(DistributionOptions));
        return selectionAdjusted;
    }

    public void SetTimeUnitLabel(string label)
    {
        if (string.Equals(TimeUnitLabel, label, StringComparison.OrdinalIgnoreCase)) return;
        TimeUnitLabel = label.ToLowerInvariant();
        OnPropertyChanged(nameof(TimeUnitLabel));
        OnPropertyChanged(nameof(TimeUnitPerLabel));
        OnPropertyChanged(nameof(ExponentialRateLabel));
        OnPropertyChanged(nameof(MeanInputLabel));
        OnPropertyChanged(nameof(TimeUnitDescription));
        OnPropertyChanged(nameof(PoissonTimeStepDescription));
        OnPropertyChanged(nameof(GuidanceText));
        OnPropertyChanged(nameof(ExponentialRateDescription));
    }

    public bool IsAllowed => _allowed.Contains(DistributionType);

    public DistributionConfiguration Build(bool validate = true)
    {
        if (validate && DistributionType == DistributionType.Exponential && HasExponentialInputError)
            throw new ArgumentException(ExponentialInputValidationMessage);

        var config = new DistributionConfiguration
        {
            DistributionType = DistributionType,
            Rate = Rate,
            PoissonLambda = PoissonLambda,
            PoissonTimeStep = PoissonTimeStep,
            Mean = Mean,
            StandardDeviation = StandardDeviation,
            Variance = Variance,
            Minimum = Minimum,
            Maximum = Maximum,
            Shape = Shape,
            Observations = validate && DistributionType == DistributionType.Empirical ? ParseObservations() : null
        };
        if (validate) config.Validate(nameof(DistributionType));
        return config;
    }

    public void SetFrom(DistributionConfiguration configuration)
    {
        DistributionType = configuration.DistributionType;
        Rate = configuration.Rate;
        PoissonLambda = configuration.PoissonLambda;
        PoissonTimeStep = configuration.PoissonTimeStep;
        if (configuration.DistributionType == DistributionType.Exponential && double.IsFinite(configuration.Rate) && configuration.Rate > 0)
            SetCanonicalRate(configuration.Rate, updateMeanText: true);
        Mean = configuration.Mean;
        StandardDeviation = configuration.StandardDeviation;
        Variance = configuration.Variance;
        Minimum = configuration.Minimum;
        Maximum = configuration.Maximum;
        Shape = configuration.Shape;
        ObservationsText = configuration.Observations is null
            ? ObservationsText
            : string.Join(", ", configuration.Observations.Select(value => value.ToString("G", CultureInfo.InvariantCulture)));
    }

    public void ConvertUnits(double factor)
    {
        if (DistributionType == DistributionType.Exponential && HasExponentialInputError)
        {
            _synchronizingExponentialInputs = true;
            try
            {
                Rate *= 1 / factor;
                if (ExponentialInputIsMean)
                {
                    _exponentialRateInputText = Rate.ToString("G", CultureInfo.InvariantCulture);
                    OnPropertyChanged(nameof(ExponentialRateInputText));
                }
                else
                {
                    _exponentialMeanInputText = (1 / Rate).ToString("G", CultureInfo.InvariantCulture);
                    OnPropertyChanged(nameof(ExponentialMeanInputText));
                }
            }
            finally { _synchronizingExponentialInputs = false; }
            OnPropertyChanged(nameof(ExponentialMean));
            OnPropertyChanged(nameof(ExponentialRateDescription));
        }
        else
        {
            Rate *= 1 / factor;
        }
        Mean *= factor;
        StandardDeviation *= factor;
        Variance *= factor * factor;
        Minimum *= factor;
        Maximum *= factor;
        PoissonTimeStep *= factor;
        OnPropertyChanged(nameof(PoissonTimeStepDescription));
        if (DistributionType == DistributionType.Empirical)
        {
            try { ObservationsText = string.Join(", ", ParseObservations().Select(value => (value * factor).ToString("G", CultureInfo.InvariantCulture))); }
            catch (FormatException) { }
        }
    }

    private double[] ParseObservations()
    {
        string[] tokens = ObservationsText.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0 || tokens.Any(token => !double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            throw new FormatException("Enter empirical observations as comma-separated finite numbers.");
        return tokens.Select(token => double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
    }

    private void SetCanonicalRate(double rate, bool updateMeanText, bool updateRate = true)
    {
        _synchronizingExponentialInputs = true;
        try
        {
            if (updateRate) Rate = rate;
            if (updateMeanText)
            {
                _exponentialMeanInputText = (1 / rate).ToString("G", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(ExponentialMeanInputText));
            }
            if (!updateMeanText || ExponentialInputIsMean)
            {
                _exponentialRateInputText = rate.ToString("G", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(ExponentialRateInputText));
            }
            SetExponentialInputError(string.Empty);
            OnPropertyChanged(nameof(ExponentialMean));
            OnPropertyChanged(nameof(ExponentialRateDescription));
        }
        finally { _synchronizingExponentialInputs = false; }
    }

    private void SetExponentialInputError(string message)
    {
        if (_exponentialInputValidationMessage == message) return;
        _exponentialInputValidationMessage = message;
        OnPropertyChanged(nameof(ExponentialInputValidationMessage));
        OnPropertyChanged(nameof(HasExponentialInputError));
        OnPropertyChanged(nameof(ExponentialRateDescription));
    }
}

public sealed record DistributionDisplayOption(DistributionType Type, string DisplayName);
