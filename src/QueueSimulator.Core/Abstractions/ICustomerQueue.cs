using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

/// <summary>
/// Abstraction for waiting customer queues supporting FCFS and priority disciplines.
/// </summary>
public interface ICustomerQueue
{
    SchedulingDiscipline Discipline { get; }

    int Count { get; }

    bool IsEmpty { get; }

    void Enqueue(Customer customer);

    Customer Dequeue();

    Customer? Peek();

    IReadOnlyList<Customer> GetQueuedCustomers();

    void Clear();
}

