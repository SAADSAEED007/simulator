using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Simulation;

/// <summary>
/// Customer waiting queue supporting FCFS and priority-based scheduling with deterministic FIFO tie-breaking.
/// </summary>
public sealed class CustomerQueue : ICustomerQueue
{
    private sealed record QueueEntry(Customer Customer, long ArrivalSequence, long EnqueueSequence) : IComparable<QueueEntry>
    {
        public int CompareTo(QueueEntry? other)
        {
            if (other is null)
            {
                return 1;
            }

            int priorityComparison = Customer.Priority.CompareTo(other.Customer.Priority);
            if (priorityComparison != 0)
            {
                return priorityComparison;
            }

            int arrivalComparison = ArrivalSequence.CompareTo(other.ArrivalSequence);
            return arrivalComparison != 0 ? arrivalComparison : EnqueueSequence.CompareTo(other.EnqueueSequence);
        }
    }

    private readonly Queue<Customer> _fifoQueue = new();
    private readonly SortedSet<QueueEntry> _priorityQueue = new();
    private readonly Dictionary<int, long> _arrivalOrderByCustomer = [];
    private long _sequenceCounter;

    public CustomerQueue(SchedulingDiscipline discipline = SchedulingDiscipline.FirstComeFirstServed)
    {
        Discipline = discipline;
    }

    public SchedulingDiscipline Discipline { get; private set; }

    public int Count => IsPriorityDiscipline ? _priorityQueue.Count : _fifoQueue.Count;

    public bool IsEmpty => Count == 0;

    private bool IsPriorityDiscipline => Discipline != SchedulingDiscipline.FirstComeFirstServed;

    public void SetDiscipline(SchedulingDiscipline discipline)
    {
        if (!IsEmpty)
        {
            throw new InvalidOperationException("Cannot change queue discipline while customers are waiting.");
        }

        Discipline = discipline;
    }

    public void Enqueue(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);

        if (IsPriorityDiscipline)
        {
            if (!_arrivalOrderByCustomer.TryGetValue(customer.Id, out long arrivalOrder))
            {
                arrivalOrder = customer.ArrivalSequence > 0 ? customer.ArrivalSequence : _sequenceCounter;
                _arrivalOrderByCustomer.Add(customer.Id, arrivalOrder);
            }
            _priorityQueue.Add(new QueueEntry(customer, arrivalOrder, _sequenceCounter++));
        }
        else
        {
            _fifoQueue.Enqueue(customer);
        }
    }

    public Customer Dequeue()
    {
        if (IsEmpty)
        {
            throw new InvalidOperationException("Customer queue is empty.");
        }

        if (IsPriorityDiscipline)
        {
            QueueEntry next = _priorityQueue.Min!;
            _priorityQueue.Remove(next);
            return next.Customer;
        }

        return _fifoQueue.Dequeue();
    }

    public Customer? Peek()
    {
        if (IsEmpty)
        {
            return null;
        }

        return IsPriorityDiscipline ? _priorityQueue.Min!.Customer : _fifoQueue.Peek();
    }

    public IReadOnlyList<Customer> GetQueuedCustomers()
    {
        return IsPriorityDiscipline
            ? _priorityQueue.Select(e => e.Customer).ToList()
            : _fifoQueue.ToList();
    }

    public void Clear()
    {
        _fifoQueue.Clear();
        _priorityQueue.Clear();
        _arrivalOrderByCustomer.Clear();
        _sequenceCounter = 0;
    }
}

