using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Events;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Random;

namespace QueueSimulator.Engine.Simulation;

/// <summary>
/// Core Discrete Event Simulation (DES) engine driving the simulation clock, FEL, queues, and servers.
/// </summary>
public sealed class DiscreteEventSimulationEngine : ISimulationEngine
{
    private const int MaximumConsecutiveZeroInterarrivalSamples = 1_000_000;
    private readonly ISimulationClock _clock;
    private readonly IFutureEventList _futureEventList;
    private readonly ICustomerQueue _customerQueue;
    private readonly IServerPool _serverPool;
    private readonly IStatisticsCollector _statisticsCollector;
    private readonly IDistributionSampler? _injectedArrivalSampler;
    private readonly IDistributionSampler? _injectedServiceSampler;
    private readonly List<SimulationTraceRecord> _trace = [];
    private readonly Dictionary<int, ManualCustomerRecord> _manualCustomers = [];

    private IRandomSource? _randomSource;
    private IDistributionSampler? _arrivalSampler;
    private IDistributionSampler? _serviceSampler;
    private long _nextEventSequence;
    private int _nextCustomerId;
    private int _generatedCustomers;
    private long _nextArrivalSequence;
    private int _consecutiveZeroInterarrivalSamples;

    public DiscreteEventSimulationEngine(
        ISimulationClock clock,
        IFutureEventList futureEventList,
        ICustomerQueue customerQueue,
        IServerPool serverPool,
        IStatisticsCollector statisticsCollector,
        IDistributionSampler? arrivalSampler = null,
        IDistributionSampler? serviceSampler = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _futureEventList = futureEventList ?? throw new ArgumentNullException(nameof(futureEventList));
        _customerQueue = customerQueue ?? throw new ArgumentNullException(nameof(customerQueue));
        _serverPool = serverPool ?? throw new ArgumentNullException(nameof(serverPool));
        _statisticsCollector = statisticsCollector ?? throw new ArgumentNullException(nameof(statisticsCollector));
        _injectedArrivalSampler = arrivalSampler;
        _injectedServiceSampler = serviceSampler;
    }

    public SimulationState State { get; private set; } = SimulationState.NotStarted;

    public SimulationTerminationReason TerminationReason { get; private set; }

    public double CurrentTime => _clock.CurrentTime;

    public SimulationConfiguration? Configuration { get; private set; }

    public IFutureEventList FutureEventList => _futureEventList;

    public ICustomerQueue CustomerQueue => _customerQueue;

    public IServerPool ServerPool => _serverPool;

    public IReadOnlyList<SimulationTraceRecord> Trace => _trace.ToList().AsReadOnly();

    public void Initialize(SimulationConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        configuration.Validate();

        Configuration = configuration;
        _clock.Reset();
        _futureEventList.Clear();
        _customerQueue.Clear();
        if (_customerQueue is CustomerQueue concreteQueue)
        {
            concreteQueue.SetDiscipline(configuration.Discipline);
        }

        _serverPool.Reset(configuration.ServerCount);
        _statisticsCollector.Reset();
        IEnumerable<int> priorityClasses = configuration.Discipline == SchedulingDiscipline.PreemptivePriority
            ? configuration.ManualCustomers is null
                ? configuration.PriorityProbabilities.Keys
                : configuration.ManualCustomers.Customers.Select(customer => customer.Priority).Distinct()
            : [];
        _statisticsCollector.SetPriorityClasses(priorityClasses);
        _trace.Clear();
        _manualCustomers.Clear();
        TerminationReason = SimulationTerminationReason.None;

        _randomSource = new SeededRandomSource(configuration.RandomSeed);
        _arrivalSampler = configuration.ManualCustomers is null
            ? _injectedArrivalSampler ?? DistributionSamplerFactory.Create(configuration.ArrivalDistribution)
            : null;
        _serviceSampler = configuration.ManualCustomers is null
            ? _injectedServiceSampler ?? DistributionSamplerFactory.Create(configuration.ServiceDistribution)
            : null;

        _nextEventSequence = 0;
        _nextCustomerId = 1;
        _generatedCustomers = 0;
        _nextArrivalSequence = 1;
        _consecutiveZeroInterarrivalSamples = 0;

        if (configuration.ManualCustomers is not null)
        {
            IEnumerable<ManualCustomerRecord> manualCustomers = configuration.ManualCustomers.Customers
                .Where(c => !configuration.MaxSimulationTime.HasValue || c.ArrivalTime < configuration.MaxSimulationTime.Value)
                .Take(configuration.MaxCustomers ?? int.MaxValue);
            foreach (ManualCustomerRecord customer in manualCustomers)
            {
                _manualCustomers.Add(customer.Id, customer);
                ScheduleEvent(customer.ArrivalTime, SimulationEventType.Arrival, customer.Id, priority: customer.Priority);
            }

            _generatedCustomers = _manualCustomers.Count;
        }

        else if (configuration.MaxSimulationTime.HasValue)
        {
            ScheduleEvent(configuration.MaxSimulationTime.Value, SimulationEventType.SimulationEnd);
            if (configuration.FirstArrivalAtTimeZero)
            {
                ScheduleInitialArrival();
            }
            else
            {
                ScheduleNextArrival(0.0);
            }
        }
        else if (configuration.FirstArrivalAtTimeZero)
        {
            ScheduleInitialArrival();
        }
        else
        {
            ScheduleNextArrival(0.0);
        }

        if (configuration.ManualCustomers is not null && configuration.MaxSimulationTime.HasValue)
        {
            ScheduleEvent(configuration.MaxSimulationTime.Value, SimulationEventType.SimulationEnd);
        }
        State = SimulationState.Initialized;
    }

    public bool Step()
    {
        if (Configuration is null || _randomSource is null ||
            (Configuration.ManualCustomers is null && (_arrivalSampler is null || _serviceSampler is null)))
        {
            throw new InvalidOperationException("Simulation engine must be initialized before stepping.");
        }

        if (State == SimulationState.Completed)
        {
            return false;
        }

        if (_futureEventList.IsEmpty)
        {
            State = SimulationState.Completed;
            TerminationReason = Configuration.MaxCustomers.HasValue && _generatedCustomers >= Configuration.MaxCustomers.Value
                ? SimulationTerminationReason.MaximumCustomersCompleted
                : SimulationTerminationReason.EventListExhausted;
            return false;
        }

        State = SimulationState.Running;
        SimulationEvent nextEvent = _futureEventList.DequeueNext();
        _clock.AdvanceTo(nextEvent.ScheduledTime);
        int queueBefore = _customerQueue.Count;
        int busyBefore = _serverPool.BusyCount;
        string outcome;

        switch (nextEvent.EventType)
        {
            case SimulationEventType.Arrival:
                HandleArrival(nextEvent);
                outcome = "ArrivalProcessed";
                break;

            case SimulationEventType.Departure:
                outcome = HandleDeparture(nextEvent) ? "DepartureProcessed" : "StaleDepartureIgnored";
                break;

            case SimulationEventType.SimulationEnd:
                _statisticsCollector.FinalizeObservation(_clock.CurrentTime);
                _futureEventList.Clear();
                State = SimulationState.Completed;
                TerminationReason = SimulationTerminationReason.MaximumSimulationTimeReached;
                outcome = "SimulationEndedAtHorizon";
                RecordTrace(nextEvent, queueBefore, busyBefore, outcome);
                return false;

            default:
                throw new ArgumentOutOfRangeException(nameof(nextEvent), $"Unsupported event type: {nextEvent.EventType}");
        }

        RecordTrace(nextEvent, queueBefore, busyBefore, outcome);

        if (_futureEventList.IsEmpty)
        {
            State = SimulationState.Completed;
            TerminationReason = Configuration.MaxCustomers.HasValue && _generatedCustomers >= Configuration.MaxCustomers.Value
                ? SimulationTerminationReason.MaximumCustomersCompleted
                : SimulationTerminationReason.EventListExhausted;
            return false;
        }

        return true;
    }

    public SimulationStatistics RunToCompletion()
    {
        if (State == SimulationState.NotStarted)
        {
            throw new InvalidOperationException("Simulation engine must be initialized before running.");
        }

        while (Step())
        {
        }

        return GetSnapshot();
    }

    public SimulationStatistics GetSnapshot() =>
        _statisticsCollector.BuildStatistics(_clock.CurrentTime, _serverPool.Servers);

    private void HandleArrival(SimulationEvent arrivalEvent)
    {
        int customerId = arrivalEvent.CustomerId
            ?? throw new InvalidOperationException("Arrival event is missing CustomerId.");

        double serviceDuration = _manualCustomers.TryGetValue(customerId, out ManualCustomerRecord? manualCustomer)
            ? manualCustomer.ServiceDuration
            : _serviceSampler!.Sample(_randomSource!);
        var customer = new Customer(customerId, _clock.CurrentTime, serviceDuration, arrivalEvent.Priority, _nextArrivalSequence++);
        _statisticsCollector.RecordArrival(customer, _clock.CurrentTime);

        Server? idleServer = _serverPool.TryGetIdleServer();
        if (idleServer is not null)
        {
            StartService(idleServer, customer);
        }
        else if (Configuration!.Discipline == SchedulingDiscipline.PreemptivePriority)
        {
            Server? preemptableServer = _serverPool.TryGetPreemptableServer(customer.Priority);
            if (preemptableServer is not null)
            {
                PreemptServer(preemptableServer, customer);
            }
            else
            {
                EnqueueCustomer(customer);
            }
        }
        else
        {
            EnqueueCustomer(customer);
        }

        if (_manualCustomers.Count == 0)
        {
            ScheduleNextArrival(_clock.CurrentTime);
        }
    }

    private bool HandleDeparture(SimulationEvent departureEvent)
    {
        int serverId = departureEvent.ServerId
            ?? throw new InvalidOperationException("Departure event is missing ServerId.");

        Server server = _serverPool.GetById(serverId);
        Customer? active = server.CurrentCustomer;
        double? expectedDeparture = active is not null && server.CurrentServiceStartTime.HasValue
            ? server.CurrentServiceStartTime.Value + active.RemainingServiceTime
            : null;
        if (active is null || active.Id != departureEvent.CustomerId || expectedDeparture != departureEvent.ScheduledTime)
        {
            return false;
        }

        Customer completed = server.ReleaseCustomer(_clock.CurrentTime);
        completed.Complete(_clock.CurrentTime);
        _statisticsCollector.RecordCompletion(completed, serverId, _clock.CurrentTime);

        bool observationWindowOpen = !Configuration!.MaxSimulationTime.HasValue ||
            _clock.CurrentTime < Configuration.MaxSimulationTime.Value;
        if (observationWindowOpen && !_customerQueue.IsEmpty)
        {
            Customer nextCustomer = _customerQueue.Dequeue();
            _statisticsCollector.RecordQueueLengthChange(_customerQueue.Count, _clock.CurrentTime);
            StartService(server, nextCustomer);
        }
        return true;
    }

    private void StartService(Server server, Customer customer)
    {
        customer.StartOrResumeService(_clock.CurrentTime);
        server.AssignCustomer(customer, _clock.CurrentTime);
        _statisticsCollector.RecordServiceStart(customer, server.Id, _clock.CurrentTime);

        double departureTime = _clock.CurrentTime + customer.RemainingServiceTime;
        if (!double.IsFinite(departureTime) || departureTime <= _clock.CurrentTime)
        {
            throw new InvalidOperationException("Service duration is too small to advance the simulation clock at the current magnitude.");
        }
        ScheduleEvent(departureTime, SimulationEventType.Departure, customer.Id, server.Id, customer.Priority);
    }

    private void PreemptServer(Server server, Customer incomingCustomer)
    {
        Customer preempted = server.ReleaseCustomer(_clock.CurrentTime);
        preempted.Preempt(_clock.CurrentTime);
        _statisticsCollector.RecordPreemption(preempted, server.Id, _clock.CurrentTime);

        _futureEventList.RemoveWhere(e =>
            e.EventType == SimulationEventType.Departure &&
            e.ServerId == server.Id &&
            e.CustomerId == preempted.Id);

        EnqueueCustomer(preempted);
        StartService(server, incomingCustomer);
    }

    private void EnqueueCustomer(Customer customer)
    {
        _customerQueue.Enqueue(customer);
        _statisticsCollector.RecordWaitingArrival(customer);
        _statisticsCollector.RecordQueueLengthChange(_customerQueue.Count, _clock.CurrentTime);
    }

    private void ScheduleNextArrival(double fromTime)
    {
        if (Configuration!.MaxCustomers.HasValue && _generatedCustomers >= Configuration.MaxCustomers.Value)
        {
            return;
        }

        double interarrival = _arrivalSampler!.Sample(_randomSource!);
        if (!double.IsFinite(interarrival) || interarrival < 0)
        {
            throw new InvalidOperationException("Interarrival duration must be finite and non-negative.");
        }

        if (interarrival == 0)
        {
            _consecutiveZeroInterarrivalSamples++;
            if (_consecutiveZeroInterarrivalSamples > MaximumConsecutiveZeroInterarrivalSamples)
            {
                throw new InvalidOperationException(
                    $"More than {MaximumConsecutiveZeroInterarrivalSamples:N0} consecutive zero interarrival samples prevented simulation time from advancing.");
            }
        }
        else
        {
            _consecutiveZeroInterarrivalSamples = 0;
        }

        double arrivalTime = fromTime + interarrival;

        if (!double.IsFinite(arrivalTime) || arrivalTime < fromTime || (interarrival > 0 && arrivalTime <= fromTime))
        {
            throw new InvalidOperationException("Interarrival duration is too small or too large to produce a future simulation timestamp.");
        }

        if (Configuration.MaxSimulationTime.HasValue && arrivalTime >= Configuration.MaxSimulationTime.Value)
        {
            return;
        }

        int customerId = _nextCustomerId++;
        _generatedCustomers++;

        int priority = SamplePriority();

        ScheduleEvent(arrivalTime, SimulationEventType.Arrival, customerId, priority: priority);
    }

    private void ScheduleInitialArrival()
    {
        if (Configuration!.MaxCustomers is <= 0 ||
            (Configuration.MaxSimulationTime.HasValue && Configuration.MaxSimulationTime.Value <= 0))
        {
            return;
        }

        int priority = SamplePriority();

        _nextCustomerId = 2;
        _generatedCustomers = 1;
        ScheduleEvent(0, SimulationEventType.Arrival, 1, priority: priority);
    }

    private void ScheduleEvent(
        double scheduledTime,
        SimulationEventType eventType,
        int? customerId = null,
        int? serverId = null,
        int priority = 0)
    {
        if (double.IsNaN(scheduledTime) || double.IsInfinity(scheduledTime) || scheduledTime < _clock.CurrentTime)
        {
            throw new ArgumentOutOfRangeException(nameof(scheduledTime),
                $"Scheduled event time must be finite and not earlier than the current clock ({_clock.CurrentTime}).");
        }

        var simulationEvent = new SimulationEvent(
            _nextEventSequence++,
            scheduledTime,
            eventType,
            customerId,
            serverId,
            priority);

        _futureEventList.Enqueue(simulationEvent);
    }

    private int SamplePriority()
    {
        if (Configuration!.Discipline == SchedulingDiscipline.FirstComeFirstServed)
        {
            return 0;
        }

        // The explicit uniform 1..3 default preserves the prior seeded sequence.
        IReadOnlyDictionary<int, double> probabilities = Configuration.PriorityProbabilities;
        if (probabilities.Count == 3 && probabilities.GetValueOrDefault(1) == 1.0 / 3 &&
            probabilities.GetValueOrDefault(2) == 1.0 / 3 && probabilities.GetValueOrDefault(3) == 1.0 / 3)
        {
            return _randomSource!.NextInt(1, 4);
        }

        double draw = _randomSource!.NextDouble();
        double totalProbability = probabilities.Values.Sum();
        double cumulative = 0;
        foreach ((int priority, double probability) in probabilities.OrderBy(pair => pair.Key))
        {
            cumulative += probability / totalProbability;
            if (draw < cumulative)
            {
                return priority;
            }
        }

        return probabilities.OrderBy(pair => pair.Key).Last().Key;
    }

    private void RecordTrace(SimulationEvent simulationEvent, int queueBefore, int busyBefore, string outcome)
    {
        _trace.Add(new SimulationTraceRecord(
            simulationEvent.SequenceNumber,
            simulationEvent.ScheduledTime,
            simulationEvent.EventType,
            simulationEvent.CustomerId,
            simulationEvent.ServerId,
            queueBefore,
            _customerQueue.Count,
            busyBefore,
            _serverPool.BusyCount,
            outcome));
    }
}

