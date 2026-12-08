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

    public string EditorTitle { get; }

    public DistributionEditorViewModel(string editorTitle) => EditorTitle = editorTitle;

    [ObservableProperty] private DistributionType _distributionType = DistributionType.Exponential;
    [ObservableProperty] private double _rate = 1;
    [ObservableProperty] private double _mean = 1;
    [ObservableProperty] private double _standardDeviation = .1;
    [ObservableProperty] private double _variance = 1;
    [ObservableProperty] private double _minimum;
    [ObservableProperty] private double _maximum = 1;
    [ObservableProperty] private int _shape = 2;
    [ObservableProperty] private string _observationsText = "1, 2, 3";

    public bool IsExponential => DistributionType == DistributionType.Exponential;
    public bool IsDeterministic => DistributionType == DistributionType.Deterministic;
    public bool IsUniform => DistributionType == DistributionType.Uniform;
    public bool IsNormal => DistributionType == DistributionType.Normal;
    public bool IsGamma => DistributionType == DistributionType.Gamma;
    public bool IsErlang => DistributionType == DistributionType.Erlang;
    public bool IsEmpirical => DistributionType == DistributionType.Empirical;

    partial void OnDistributionTypeChanged(DistributionType value)
    {
        OnPropertyChanged(nameof(IsExponential));
        OnPropertyChanged(nameof(IsDeterministic));
        OnPropertyChanged(nameof(IsUniform));
        OnPropertyChanged(nameof(IsNormal));
        OnPropertyChanged(nameof(IsGamma));
        OnPropertyChanged(nameof(IsErlang));
        OnPropertyChanged(nameof(IsEmpirical));
    }

    public void SetAllowed(IEnumerable<DistributionType> types)
    {
        _allowed = types.ToHashSet();
        AvailableDistributions = Enum.GetValues<DistributionType>()
            .Where(type => type != DistributionType.General && _allowed.Contains(type)).ToArray();
        OnPropertyChanged(nameof(AvailableDistributions));
    }

    public bool IsAllowed => _allowed.Contains(DistributionType);

    public DistributionConfiguration Build()
    {
        var config = new DistributionConfiguration
        {
            DistributionType = DistributionType,
            Rate = Rate,
            Mean = Mean,
            StandardDeviation = StandardDeviation,
            Variance = Variance,
            Minimum = Minimum,
            Maximum = Maximum,
            Shape = Shape,
            Observations = DistributionType == DistributionType.Empirical ? ParseObservations() : null
        };
        config.Validate(nameof(DistributionType));
        return config;
    }

    public void SetFrom(DistributionConfiguration configuration)
    {
        DistributionType = configuration.DistributionType;
        Rate = configuration.Rate;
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
        Rate *= 1 / factor;
        Mean *= factor;
        StandardDeviation *= factor;
        Variance *= factor * factor;
        Minimum *= factor;
        Maximum *= factor;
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
}
