using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Coordinates the discrete event simulation lifecycle.
/// </summary>
public interface ISimulationEngine
{
    SimulationState State { get; }

    SimulationTerminationReason TerminationReason { get; }

    double CurrentTime { get; }

    SimulationConfiguration? Configuration { get; }

    IFutureEventList FutureEventList { get; }

    ICustomerQueue CustomerQueue { get; }

    IServerPool ServerPool { get; }

    IReadOnlyList<SimulationTraceRecord> Trace { get; }

    void Initialize(SimulationConfiguration configuration);

    bool Step();

    SimulationStatistics RunToCompletion();

    SimulationStatistics GetSnapshot();
}

