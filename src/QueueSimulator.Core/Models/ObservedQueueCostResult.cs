namespace QueueSimulator.Core.Models;

/// <summary>Accumulated costs from an actual finite DES observation interval.</summary>
public sealed record ObservedQueueCostResult(
    double ObservationDuration,
    double QueueArea,
    double SystemArea,
    double ObservedOperatingCost,
    double ObservedQueueWaitingCost,
    double ObservedTimeInSystemCost,
    double ApplicableCustomerCost,
    double TotalAccumulatedCost,
    double? AverageTotalCostRate,
    string CurrencyLabel,
    string TimeUnitLabel);
