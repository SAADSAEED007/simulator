using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

public sealed record KolmogorovSmirnovTestRequest
{
    public required GoodnessOfFitDistribution Distribution { get; init; }
    public GoodnessOfFitParameterMode ParameterMode { get; init; } = GoodnessOfFitParameterMode.Fixed;
    public GoodnessOfFitInputMode InputMode { get; init; } = GoodnessOfFitInputMode.RawObservations;
    public IReadOnlyList<double> Observations { get; init; } = [];
    public double SignificanceLevel { get; init; } = 0.05;
    public int GeneratedSampleSize { get; init; } = 500;
    public int RandomSeed { get; init; } = 42121;
    public int BootstrapReplications { get; init; } = 999;
    public int BootstrapSeed { get; init; } = 92117;
}
