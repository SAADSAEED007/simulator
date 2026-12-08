using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Visualization;

/// <summary>Builds chart data only from immutable simulation results and the actual event trace.</summary>
public sealed class SimulationVisualizationDataService : ISimulationVisualizationDataService
{
    public SimulationVisualizationData Create(
        SimulationStatistics statistics,
        IReadOnlyList<SimulationTraceRecord> trace,
        SimulationConfiguration? configuration)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        ArgumentNullException.ThrowIfNull(trace);

        double horizon = statistics.TotalSimulationTime;
        int serverCount = configuration?.ServerCount ?? statistics.ServerResults.Count;
        List<GanttLaneData> lanes = BuildGantt(statistics.GanttSegments, serverCount, horizon);
        Dictionary<int, long> arrivalOrder = trace
            .Where(record => record.EventType == SimulationEventType.Arrival && record.CustomerId.HasValue)
            .GroupBy(record => record.CustomerId!.Value)
            .ToDictionary(group => group.Key, group => group.Min(record => record.SequenceNumber));
        CustomerResult[] customers = statistics.CustomerResults
            .OrderBy(customer => customer.ArrivalTime)
            .ThenBy(customer => arrivalOrder.GetValueOrDefault(customer.Id, long.MaxValue))
            .ThenBy(customer => customer.Id)
            .ToArray();

        var waiting = customers.Select(customer => new CustomerMetricPoint(
            customer.Id,
            customer.ArrivalTime,
            customer.Status == CustomerStatus.Completed ? customer.WaitingTime : null,
            customer.Status == CustomerStatus.Completed)).ToArray();

        var turnaround = customers.Select(customer => new CustomerMetricPoint(
            customer.Id,
            customer.ArrivalTime,
            customer.Status == CustomerStatus.Completed && customer.DepartureTime.HasValue
                ? customer.DepartureTime.Value - customer.ArrivalTime
                : null,
            customer.Status == CustomerStatus.Completed && customer.DepartureTime.HasValue)).ToArray();

        var arrivals = customers.Select(customer => new ArrivalMetricPoint(
            customer.Id,
            customer.ArrivalTime,
            customer.InterarrivalTime)).ToArray();

        List<QueueLengthInterval> queueIntervals = BuildQueueIntervals(trace, horizon);
        double queueArea = queueIntervals.Sum(interval => interval.Duration * interval.QueueLength);
        bool priorityApplicable = configuration?.Discipline == SchedulingDiscipline.PreemptivePriority;
        PriorityStatistics[] priorityStats = statistics.PriorityStatistics.OrderBy(item => item.Priority).ToArray();
        var priorityWaiting = priorityStats.Select(item => new PriorityMetricPoint(
            item.Priority, item.CompletedCustomers, item.AverageWaitingTime)).ToArray();
        var priorityTurnaround = priorityStats.Select(item => new PriorityMetricPoint(
            item.Priority, item.CompletedCustomers, item.AverageTurnaroundTime)).ToArray();

        return new SimulationVisualizationData(
            lanes.AsReadOnly(), waiting, arrivals, turnaround, queueIntervals.AsReadOnly(),
            priorityWaiting, priorityTurnaround, priorityApplicable,
            statistics.CompletedCustomers, horizon, queueArea);
    }

    private static List<GanttLaneData> BuildGantt(
        IReadOnlyList<GanttSegment> source,
        int serverCount,
        double horizon)
    {
        var result = new List<GanttLaneData>(serverCount);
        for (int serverId = 1; serverId <= serverCount; serverId++)
        {
            GanttSegment[] segments = source.Where(segment => segment.ServerId == serverId)
                .Where(segment => segment.EndTime > segment.StartTime && segment.StartTime < horizon)
                .OrderBy(segment => segment.StartTime)
                .ThenBy(segment => segment.EndTime)
                .ToArray();
            var intervals = new List<GanttIntervalData>();
            double cursor = 0;
            foreach (GanttSegment segment in segments)
            {
                double start = Math.Clamp(segment.StartTime, 0, horizon);
                double end = Math.Clamp(segment.EndTime, 0, horizon);
                if (start > cursor)
                    intervals.Add(new GanttIntervalData(serverId, null, cursor, start, null, true, false, false));
                if (end > start)
                    intervals.Add(new GanttIntervalData(serverId, segment.CustomerId, start, end,
                        segment.Priority, false, segment.WasPreempted, segment.WasTruncated));
                cursor = Math.Max(cursor, end);
            }

            if (horizon > cursor)
                intervals.Add(new GanttIntervalData(serverId, null, cursor, horizon, null, true, false, false));
            result.Add(new GanttLaneData(serverId, intervals.AsReadOnly()));
        }

        return result;
    }

    private static List<QueueLengthInterval> BuildQueueIntervals(
        IReadOnlyList<SimulationTraceRecord> trace,
        double horizon)
    {
        var intervals = new List<QueueLengthInterval>();
        if (horizon <= 0) return intervals;

        double cursor = 0;
        int queueLength = 0;
        foreach (IGrouping<double, SimulationTraceRecord> sameTime in trace
            .Where(record => record.Timestamp >= 0 && record.Timestamp <= horizon)
            .OrderBy(record => record.Timestamp)
            .ThenBy(record => record.SequenceNumber)
            .GroupBy(record => record.Timestamp))
        {
            double timestamp = sameTime.Key;
            if (timestamp > cursor)
                intervals.Add(new QueueLengthInterval(cursor, timestamp, queueLength));
            queueLength = sameTime.Last().QueueLengthAfter;
            cursor = timestamp;
        }

        if (horizon > cursor)
            intervals.Add(new QueueLengthInterval(cursor, horizon, queueLength));
        return intervals;
    }
}
