namespace QueueSimulator.Core.Models;

public sealed record GoodnessOfFitBinResult(
    string Category,
    long ObservedFrequency,
    double TheoreticalProbability,
    double ExpectedFrequency,
    double Difference,
    double SquaredDifference,
    double ChiSquareContribution,
    IReadOnlyList<string> OriginalCategories)
{
    public string OriginalCategorySummary => string.Join("; ", OriginalCategories);
}
