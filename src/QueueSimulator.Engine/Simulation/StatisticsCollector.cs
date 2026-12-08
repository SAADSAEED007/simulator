using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Models;
using System.Collections.ObjectModel;

namespace QueueSimulator.Engine.Simulation;

/// <summary>
/// Collects real discrete-event observations and computes queueing analytics.
/// </summary>
public sealed class StatisticsCollector : IStatisticsCollector
{
    private readonly List<Customer> _completedCustomers = [];
    private readonly Dictionary<int, Customer> _allCustomers = [];
    private readonly Dictionary<int, int> _serverCompletionCounts = [];
    private readonly HashSet<int> _configuredPriorities = [];
    private readonly List<GanttSegment> _ganttSegments = [];
    private readonly Dictionary<int, (int CustomerId, double StartTime, int Priority)> _activeSegments = new();

    private int _totalArrivals;
    private int _preemptionCount;
    private double? _lastArrivalTime;
    private double _interarrivalSum;
    private int _interarrivalCount;

    private int _currentQueueLength;
    private double _lastQueueChangeTime;
    private double _queueLengthArea;
    private int _maxObservedQueueLength;
    private int _currentSystemCount;
    private double _lastSystemChangeTime;
    private double _systemCountArea;
    private double _emptySystemArea;
    private readonly HashSet<int> _waitedCustomerIds = [];
    private readonly HashSet<int> _waitingArrivalCandidates = [];
    private readonly HashSet<int> _finalizedActiveServers = [];

    public void Reset()
    {
        _completedCustomers.Clear();
        _allCustomers.Clear();
        _serverCompletionCounts.Clear();
        _configuredPriorities.Clear();
        _ganttSegments.Clear();
        _activeSegments.Clear();
        _totalArrivals = 0;
        _preemptionCount = 0;
        _lastArrivalTime = null;
        _interarrivalSum = 0;
        _interarrivalCount = 0;
        _currentQueueLength = 0;
        _lastQueueChangeTime = 0;
        _queueLengthArea = 0;
        _maxObservedQueueLength = 0;
        _currentSystemCount = 0;
        _lastSystemChangeTime = 0;
        _systemCountArea = 0;
        _emptySystemArea = 0;
        _waitedCustomerIds.Clear();
        _waitingArrivalCandidates.Clear();
        _finalizedActiveServers.Clear();
    }

    public void SetPriorityClasses(IEnumerable<int> priorities)
    {
        ArgumentNullException.ThrowIfNull(priorities);
        _configuredPriorities.Clear();
        _configuredPriorities.UnionWith(priorities);
    }

    public void RecordArrival(Customer customer, double time)
    {
        ArgumentNullException.ThrowIfNull(customer);

        _totalArrivals++;
        _allCustomers[customer.Id] = customer;
        customer.SetInterarrivalTime(_lastArrivalTime.HasValue ? time - _lastArrivalTime.Value : null);
        UpdateSystemCount(1, time);
        if (_lastArrivalTime.HasValue)
        {
            _interarrivalSum += Math.Max(0, time - _lastArrivalTime.Value);
            _interarrivalCount++;
        }

        _lastArrivalTime = time;
    }

    public void RecordWaitingArrival(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        // A same-time departure may dispatch an arrival that was briefly enqueued
        // before it received service. Count actual positive delay, not queue churn.
        // Customers preempted after service began are not new arrival candidates.
        if (!customer.FirstServiceStartTime.HasValue)
        {
            _waitingArrivalCandidates.Add(customer.Id);
        }
    }

    public void RecordServiceStart(Customer customer, int serverId, double time)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (_waitingArrivalCandidates.Remove(customer.Id))
        {
            if (time > customer.ArrivalTime)
            {
                _waitedCustomerIds.Add(customer.Id);
            }
        }
        _activeSegments[serverId] = (customer.Id, time, customer.Priority);
    }

    public void RecordPreemption(Customer customer, int serverId, double time)
    {
        ArgumentNullException.ThrowIfNull(customer);
        _preemptionCount++;

        if (_activeSegments.Remove(serverId, out var segment))
        {
            _ganttSegments.Add(new GanttSegment(
                serverId,
                segment.CustomerId,
                segment.StartTime,
                time,
                segment.Priority,
                WasPreempted: true));
        }
    }

    public void RecordCompletion(Customer customer, int serverId, double time)
    {
        ArgumentNullException.ThrowIfNull(customer);
        _completedCustomers.Add(customer);
        _serverCompletionCounts[serverId] = _serverCompletionCounts.GetValueOrDefault(serverId) + 1;
        UpdateSystemCount(-1, time);

        if (_activeSegments.Remove(serverId, out var segment))
        {
            _ganttSegments.Add(new GanttSegment(
                serverId,
                segment.CustomerId,
                segment.StartTime,
                time,
                segment.Priority,
                WasPreempted: false));
        }
    }

    public void RecordQueueLengthChange(int newQueueLength, double time)
    {
        if (newQueueLength < 0 || double.IsNaN(time) || double.IsInfinity(time) || time < _lastQueueChangeTime)
        {
            throw new ArgumentOutOfRangeException(nameof(time), "Queue observations must be finite and monotonic.");
        }

        double elapsed = Math.Max(0, time - _lastQueueChangeTime);
        _queueLengthArea += _currentQueueLength * elapsed;
        _currentQueueLength = newQueueLength;
        _lastQueueChangeTime = time;

        if (newQueueLength > _maxObservedQueueLength)
        {
            _maxObservedQueueLength = newQueueLength;
        }
    }

    public void FinalizeObservation(double time)
    {
        if (double.IsNaN(time) || double.IsInfinity(time) || time < _lastQueueChangeTime)
        {
            throw new ArgumentOutOfRangeException(nameof(time), "Observation time must be finite and monotonic.");
        }

        foreach ((int serverId, (int customerId, double startTime, int priority) segment) in _activeSegments)
        {
            if (_finalizedActiveServers.Add(serverId))
            {
                _ganttSegments.Add(new GanttSegment(
                    serverId,
                    segment.customerId,
                    segment.startTime,
                    time,
                    segment.priority,
                    WasPreempted: false,
                    WasTruncated: true));
            }
        }
    }

    public SimulationStatistics BuildStatistics(double currentTime, IReadOnlyList<Server> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);

        double tailElapsed = Math.Max(0, currentTime - _lastQueueChangeTime);
        double totalQueueArea = _queueLengthArea + (_currentQueueLength * tailElapsed);
        double avgQueueLength = currentTime > 0 ? totalQueueArea / currentTime : 0;

        double systemTailElapsed = Math.Max(0, currentTime - _lastSystemChangeTime);
        double totalSystemArea = _systemCountArea + _currentSystemCount * systemTailElapsed;
        double avgNumberInSystem = currentTime > 0 ? totalSystemArea / currentTime : 0;

        double avgWaiting = _completedCustomers.Count > 0
            ? _completedCustomers.Average(c => c.WaitingTime ?? 0)
            : 0;

        double avgTurnaround = _completedCustomers.Count > 0
            ? _completedCustomers.Average(c => c.TurnaroundTime ?? 0)
            : 0;

        double avgInterarrival = _interarrivalCount > 0
            ? _interarrivalSum / _interarrivalCount
            : 0;

        double avgResponse = _completedCustomers.Count > 0
            ? _completedCustomers.Average(c => c.ResponseTime ?? 0)
            : 0;
        double avgRequiredService = _allCustomers.Count > 0
            ? _allCustomers.Values.Average(c => c.ServiceDuration)
            : 0;

        var utilizations = new Dictionary<int, double>(servers.Count);
        List<GanttSegment> ganttSegments = _ganttSegments.ToList();
        foreach (Server server in servers)
        {
            double ongoingBusy = !server.IsIdle && server.CurrentServiceStartTime.HasValue
                ? Math.Max(0, currentTime - server.CurrentServiceStartTime.Value)
                : 0;

            double totalBusy = server.TotalBusyTime + ongoingBusy;
            utilizations[server.Id] = currentTime > 0 ? Math.Clamp(totalBusy / currentTime, 0, 1) : 0;

            if (_activeSegments.TryGetValue(server.Id, out var segment) && !_finalizedActiveServers.Contains(server.Id))
            {
                ganttSegments.Add(new GanttSegment(
                    server.Id,
                    segment.CustomerId,
                    segment.StartTime,
                    currentTime,
                    segment.Priority,
                    WasPreempted: false));
            }
        }

        double observedBusyTime = utilizations.Count > 0
            ? utilizations.Values.Sum() * currentTime
            : 0;
        double observedCapacityTime = servers.Count * currentTime;
        double observedIdleTime = Math.Max(0, observedCapacityTime - observedBusyTime);
        double overallUtilization = observedCapacityTime > 0 ? observedBusyTime / observedCapacityTime : 0;
        double meanBusyServers = currentTime > 0 ? observedBusyTime / currentTime : 0;
        var serverResults = servers.Select(server =>
        {
            double busy = server.TotalBusyTime + (!server.IsIdle && server.CurrentServiceStartTime.HasValue
                ? Math.Max(0, currentTime - server.CurrentServiceStartTime.Value)
                : 0);
            busy = Math.Clamp(busy, 0, currentTime);
            List<GanttSegment> segments = ganttSegments.Where(g => g.ServerId == server.Id).ToList();
            int completions = _serverCompletionCounts.GetValueOrDefault(server.Id);
            return new ServerResult(server.Id, completions, busy, Math.Max(0, currentTime - busy),
                currentTime > 0 ? busy / currentTime : 0, segments.AsReadOnly(), !server.IsIdle);
        }).ToList().AsReadOnly();
        double allBusyTime = GetAllBusyArea(servers, currentTime);
        double emptySystemTime = GetEmptySystemArea(currentTime);
        var customerResults = _allCustomers.Values
            .OrderBy(c => c.Id)
            .Select(c => new CustomerResult(
                c.Id,
                c.ArrivalTime,
                c.InterarrivalTime,
                c.ServiceDuration,
                c.GetRemainingServiceTimeAt(currentTime),
                c.FirstServiceStartTime,
                c.CompletionTime,
                c.WaitingTime,
                c.TurnaroundTime,
                c.ResponseTime,
                c.AssignedServerId,
                c.Status,
                c.Priority,
                c.PreemptionCount))
            .ToList();
        var customersByPriority = _allCustomers.Values.GroupBy(customer => customer.Priority)
            .ToDictionary(group => group.Key, group => group.ToArray());
        IReadOnlyList<PriorityStatistics> priorityStatistics = _configuredPriorities
            .Union(customersByPriority.Keys)
            .Order()
            .Select(priority =>
            {
                Customer[] admitted = customersByPriority.GetValueOrDefault(priority) ?? [];
                Customer[] completed = admitted.Where(customer => customer.Status == QueueSimulator.Core.Enums.CustomerStatus.Completed).ToArray();
                return new PriorityStatistics(
                    priority,
                    admitted.Length,
                    completed.Length,
                    admitted.Length - completed.Length,
                    completed.Length > 0 ? completed.Average(customer => customer.WaitingTime!.Value) : null,
                    completed.Length > 0 ? completed.Average(customer => customer.ResponseTime!.Value) : null,
                    completed.Length > 0 ? completed.Average(customer => customer.TurnaroundTime!.Value) : null,
                    admitted.Length > 0 ? admitted.Average(customer => customer.ServiceDuration) : null,
                    admitted.Sum(customer => customer.PreemptionCount));
            })
            .ToList()
            .AsReadOnly();

        return new SimulationStatistics
        {
            TotalArrivals = _totalArrivals,
            CompletedCustomers = _completedCustomers.Count,
            PreemptionCount = _preemptionCount,
            TotalSimulationTime = currentTime,
            AverageWaitingTime = avgWaiting,
            AverageTurnaroundTime = avgTurnaround,
            AverageResponseTime = avgResponse,
            AverageRequiredServiceDuration = avgRequiredService,
            AverageInterarrivalTime = avgInterarrival,
            TimeWeightedAverageQueueLength = avgQueueLength,
            TimeWeightedAverageNumberInSystem = avgNumberInSystem,
            MaxObservedQueueLength = _maxObservedQueueLength,
            ObservedBusyTime = observedBusyTime,
            ObservedIdleTime = observedIdleTime,
            OverallCapacityUtilization = overallUtilization,
            MeanBusyServers = meanBusyServers,
            ProbabilityAllServersBusy = currentTime > 0 ? allBusyTime / currentTime : 0,
            ProbabilitySystemEmpty = currentTime > 0 ? emptySystemTime / currentTime : 0,
            ProbabilityAnArrivalWaited = _totalArrivals > 0
                ? (double)(_waitedCustomerIds.Count + _waitingArrivalCandidates.Count) / _totalArrivals
                : 0,
            ProbabilityCustomerExperiencedAnyWaiting = _totalArrivals > 0
                ? (double)_allCustomers.Values.Count(customer => customer.GetWaitingTimeAt(currentTime) > 0) / _totalArrivals
                : 0,
            Throughput = currentTime > 0 ? (double)_completedCustomers.Count / currentTime : 0,
            ServerUtilizations = new ReadOnlyDictionary<int, double>(utilizations),
            GanttSegments = ganttSegments.AsReadOnly(),
            CustomerResults = customerResults.AsReadOnly(),
            ServerResults = serverResults,
            PriorityStatistics = priorityStatistics
        };
    }

    private double GetAllBusyArea(IReadOnlyList<Server> servers, double endTime)
    {
        // Event snapshots do not retain the full busy-count path; derive the all-busy
        // interval exactly from service intervals, partitioned at every segment edge.
        if (servers.Count == 0) return 0;
        List<GanttSegment> segments = _ganttSegments.ToList();
        foreach (var (serverId, active) in _activeSegments)
            if (!_finalizedActiveServers.Contains(serverId))
                segments.Add(new GanttSegment(serverId, active.CustomerId, active.StartTime, endTime, active.Priority, false));
        double area = 0;
        double[] points = segments.SelectMany(s => new[] { s.StartTime, s.EndTime }).Append(0).Append(endTime).Distinct().Order().ToArray();
        for (int i = 1; i < points.Length; i++)
        {
            double mid = (points[i - 1] + points[i]) / 2;
            int busy = segments.Count(s => s.StartTime <= mid && s.EndTime > mid);
            if (busy == servers.Count) area += points[i] - points[i - 1];
        }
        return area;
    }

    private double GetEmptySystemArea(double endTime)
    {
        // Reconstruct empty periods from population transitions retained as trace points.
        // This collector is updated at arrivals and departures; preserve the intervals explicitly.
        return _emptySystemArea + (_currentSystemCount == 0 ? Math.Max(0, endTime - _lastSystemChangeTime) : 0);
    }

    private void UpdateSystemCount(int delta, double time)
    {
        if (delta < 0 && _currentSystemCount == 0)
        {
            throw new InvalidOperationException("System population cannot become negative.");
        }

        if (!double.IsFinite(time) || time < _lastSystemChangeTime)
        {
            throw new ArgumentOutOfRangeException(nameof(time), "System observations must be finite and monotonic.");
        }

        _systemCountArea += _currentSystemCount * (time - _lastSystemChangeTime);
        if (_currentSystemCount == 0)
        {
            _emptySystemArea += time - _lastSystemChangeTime;
        }
        _currentSystemCount += delta;
        _lastSystemChangeTime = time;
    }
}

