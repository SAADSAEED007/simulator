using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>
/// Immutable record of one event removed from and processed by the FEL.
/// </summary>
public sealed record SimulationTraceRecord(
    long SequenceNumber,
    double Timestamp,
    SimulationEventType EventType,
    int? CustomerId,
    int? ServerId,
    int QueueLengthBefore,
    int QueueLengthAfter,
    int BusyServersBefore,
    int BusyServersAfter,
    string Outcome);
