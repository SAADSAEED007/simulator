using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>A nullable analytical value whose mathematical status is explicit.</summary>
public sealed record QueueingAnalysisMetric(double? Value, AnalysisValueStatus Status, string? Note = null)
{
    public static QueueingAnalysisMetric Exact(double value, string? note = null) => Create(value, AnalysisValueStatus.Exact, note);
    public static QueueingAnalysisMetric Approximate(double value, string? note = null) => Create(value, AnalysisValueStatus.Approximate, note);
    public static QueueingAnalysisMetric Unavailable(string? note = null) => new(null, AnalysisValueStatus.Unavailable, note);
    public static QueueingAnalysisMetric NoFiniteSteadyState(string? note = null) => new(null, AnalysisValueStatus.NoFiniteSteadyState, note);

    private static QueueingAnalysisMetric Create(double value, AnalysisValueStatus status, string? note)
    {
        if (!double.IsFinite(value))
        {
            return Unavailable(note ?? "The value is outside the finite floating-point range.");
        }

        return new(value, status, note);
    }
}
