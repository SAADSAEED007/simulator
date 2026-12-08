namespace QueueSimulator.Core.Models;

public sealed record KolmogorovSmirnovPointResult(
    int ObservationIndex,
    double SortedObservation,
    double TheoreticalCdf,
    double LowerEmpiricalCdf,
    double UpperEmpiricalCdf,
    double DPlusContribution,
    double DMinusContribution);
