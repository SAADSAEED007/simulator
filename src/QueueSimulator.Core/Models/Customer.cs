using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>
/// Represents a single customer entity flowing through the queueing system.
/// Lower numeric <see cref="Priority"/> values indicate higher scheduling priority.
/// </summary>
public sealed class Customer
{
    public Customer(int id, double arrivalTime, double serviceDuration, int priority = 0, long arrivalSequence = 0)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "Customer ID must be positive.");
        }

        if (double.IsNaN(arrivalTime) || double.IsInfinity(arrivalTime) || arrivalTime < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(arrivalTime), "ArrivalTime must be finite and non-negative.");
        }

        if (double.IsNaN(serviceDuration) || double.IsInfinity(serviceDuration) || serviceDuration <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(serviceDuration), "ServiceDuration must be finite and positive.");
        }

        Id = id;
        ArrivalTime = arrivalTime;
        ServiceDuration = serviceDuration;
        RemainingServiceTime = serviceDuration;
        Priority = priority;
        ArrivalSequence = arrivalSequence;
        Status = CustomerStatus.Waiting;
        _waitingSince = arrivalTime;
    }

    public int Id { get; }

    public double ArrivalTime { get; }

    public double? InterarrivalTime { get; private set; }

    public double ServiceDuration { get; }

    public double RemainingServiceTime { get; private set; }

    /// <summary>
    /// Scheduling priority (lower numeric value = higher priority; 0 is default).
    /// </summary>
    public int Priority { get; }

    /// <summary>Stable admission-order key used to preserve FIFO within a priority class across preemptions.</summary>
    public long ArrivalSequence { get; }

    public CustomerStatus Status { get; private set; }

    public double? FirstServiceStartTime { get; private set; }

    public double? LastResumedTime { get; private set; }

    public double? CompletionTime { get; private set; }

    public int PreemptionCount { get; private set; }

    public int? AssignedServerId { get; private set; }

    private double _accumulatedWaitingTime;
    private double? _waitingSince;

    public double? TurnaroundTime => CompletionTime.HasValue ? CompletionTime.Value - ArrivalTime : null;

    public double? WaitingTime => CompletionTime.HasValue ? _accumulatedWaitingTime : null;

    public double GetWaitingTimeAt(double time)
    {
        if (!double.IsFinite(time) || time < ArrivalTime)
        {
            throw new ArgumentOutOfRangeException(nameof(time));
        }

        return _accumulatedWaitingTime + (_waitingSince.HasValue ? Math.Max(0, time - _waitingSince.Value) : 0);
    }

    public double GetRemainingServiceTimeAt(double time)
    {
        if (!double.IsFinite(time) || time < ArrivalTime)
        {
            throw new ArgumentOutOfRangeException(nameof(time));
        }

        return Status == CustomerStatus.InService && LastResumedTime.HasValue
            ? Math.Max(0, RemainingServiceTime - Math.Max(0, time - LastResumedTime.Value))
            : RemainingServiceTime;
    }

    public double? ResponseTime => FirstServiceStartTime.HasValue
        ? FirstServiceStartTime.Value - ArrivalTime
        : null;

    public void AssignToServer(int serverId)
    {
        if (serverId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(serverId));
        }

        AssignedServerId = serverId;
    }

    public void SetInterarrivalTime(double? interarrivalTime)
    {
        if (interarrivalTime.HasValue && (!double.IsFinite(interarrivalTime.Value) || interarrivalTime.Value < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(interarrivalTime));
        }

        InterarrivalTime = interarrivalTime;
    }

    public void StartOrResumeService(double currentTime)
    {
        if (!double.IsFinite(currentTime) || currentTime < ArrivalTime)
        {
            throw new ArgumentOutOfRangeException(nameof(currentTime), "Service start time cannot precede arrival time.");
        }

        if (_waitingSince.HasValue)
        {
            _accumulatedWaitingTime += Math.Max(0, currentTime - _waitingSince.Value);
            _waitingSince = null;
        }

        FirstServiceStartTime ??= currentTime;
        LastResumedTime = currentTime;
        Status = CustomerStatus.InService;
    }

    public void Preempt(double currentTime)
    {
        if (Status != CustomerStatus.InService || !LastResumedTime.HasValue)
        {
            throw new InvalidOperationException($"Customer {Id} cannot be preempted in state {Status}.");
        }

        if (!double.IsFinite(currentTime) || currentTime < LastResumedTime.Value)
        {
            throw new ArgumentOutOfRangeException(nameof(currentTime), "Preemption time cannot precede service start time.");
        }

        double elapsed = currentTime - LastResumedTime.Value;
        RemainingServiceTime = Math.Max(0, RemainingServiceTime - elapsed);
        LastResumedTime = null;
        _waitingSince = currentTime;
        PreemptionCount++;
        Status = CustomerStatus.Preempted;
    }

    public void Complete(double currentTime)
    {
        if (Status != CustomerStatus.InService || !double.IsFinite(currentTime) || currentTime < ArrivalTime)
        {
            throw new InvalidOperationException($"Customer {Id} cannot complete in state {Status}.");
        }

        RemainingServiceTime = 0;
        _waitingSince = null;
        CompletionTime = currentTime;
        Status = CustomerStatus.Completed;
    }
}

