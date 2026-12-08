using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record GoodnessOfFitTestRequest
{
    public required GoodnessOfFitDistribution Distribution { get; init; }
    public GoodnessOfFitParameterMode ParameterMode { get; init; } = GoodnessOfFitParameterMode.Fixed;
    public GoodnessOfFitInputMode InputMode { get; init; } = GoodnessOfFitInputMode.RawObservations;
    public IReadOnlyList<double> Observations { get; init; } = [];
    public IReadOnlyList<ObservedFrequencyBin> FrequencyBins { get; init; } = [];
    public IReadOnlyList<double> CustomBoundaries { get; init; } = [];
    public bool AutomaticBins { get; init; } = true;
    public double SignificanceLevel { get; init; } = 0.05;
    public double MinimumExpectedFrequency { get; init; } = 5;
    public int GeneratedSampleSize { get; init; } = 500;
    public int RandomSeed { get; init; } = 42011;
}
