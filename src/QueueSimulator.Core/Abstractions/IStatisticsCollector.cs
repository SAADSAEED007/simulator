using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Collects real-time simulation events and computes queueing analytics.
/// </summary>
public interface IStatisticsCollector
{
    void Reset();

    void SetPriorityClasses(IEnumerable<int> priorities);

    void RecordArrival(Customer customer, double time);

    void RecordWaitingArrival(Customer customer);

    void RecordServiceStart(Customer customer, int serverId, double time);

    void RecordPreemption(Customer customer, int serverId, double time);

    void RecordCompletion(Customer customer, int serverId, double time);

    void RecordQueueLengthChange(int newQueueLength, double time);

    void FinalizeObservation(double time);

    SimulationStatistics BuildStatistics(double currentTime, IReadOnlyList<Server> servers);
}

