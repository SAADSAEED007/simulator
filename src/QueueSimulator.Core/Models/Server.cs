using QueueSimulator.Core.Enums;

namespace QueueSimulator.Core.Models;

/// <summary>
/// Represents a single service channel in the queueing system.
/// </summary>
public sealed class Server
{
    public Server(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "Server ID must be positive.");
        }

        Id = id;
    }

    public int Id { get; }

    public ServerState State { get; private set; } = ServerState.Idle;

    public Customer? CurrentCustomer { get; private set; }

    public double? CurrentServiceStartTime { get; private set; }

    public double TotalBusyTime { get; private set; }

    public bool IsIdle => State == ServerState.Idle;

    public void AssignCustomer(Customer customer, double currentTime)
    {
        ArgumentNullException.ThrowIfNull(customer);

        if (!double.IsFinite(currentTime) || currentTime < customer.ArrivalTime)
        {
            throw new ArgumentOutOfRangeException(nameof(currentTime), "Service time must be finite and not precede arrival.");
        }

        if (!IsIdle)
        {
            throw new InvalidOperationException($"Server {Id} is already busy with customer {CurrentCustomer?.Id}.");
        }

        CurrentCustomer = customer;
        customer.AssignToServer(Id);
        CurrentServiceStartTime = currentTime;
        State = ServerState.Busy;
    }

    public Customer ReleaseCustomer(double currentTime)
    {
        if (IsIdle || CurrentCustomer is null || !CurrentServiceStartTime.HasValue)
        {
            throw new InvalidOperationException($"Server {Id} is idle and has no customer to release.");
        }

        if (!double.IsFinite(currentTime) || currentTime < CurrentServiceStartTime.Value)
        {
            throw new ArgumentOutOfRangeException(nameof(currentTime), "Release time cannot precede service start time.");
        }

        double busyDuration = Math.Max(0, currentTime - CurrentServiceStartTime.Value);
        TotalBusyTime += busyDuration;

        Customer released = CurrentCustomer;
        CurrentCustomer = null;
        CurrentServiceStartTime = null;
        State = ServerState.Idle;

        return released;
    }
}

