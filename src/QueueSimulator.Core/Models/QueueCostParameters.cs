using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>Monetary rates expressed in the selected currency and time unit.</summary>
public sealed record QueueCostParameters(
    QueueCostMode CostMode,
    double ServerOperatingCostPerServerTimeUnit,
    double QueueWaitingCostPerCustomerTimeUnit,
    double TimeInSystemCostPerCustomerTimeUnit,
    string CurrencyLabel,
    string TimeUnitLabel);
