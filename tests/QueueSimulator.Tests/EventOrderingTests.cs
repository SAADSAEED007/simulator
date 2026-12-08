using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Events;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class EventOrderingTests
{
    [Fact]
    public void FutureEventList_OutOfOrderInsertion_DequeuesInChronologicalOrder()
    {
        var fel = new FutureEventList();

        fel.Enqueue(new SimulationEvent(1, 10.5, SimulationEventType.Departure, customerId: 1, serverId: 1));
        fel.Enqueue(new SimulationEvent(2, 2.0, SimulationEventType.Arrival, customerId: 2));
        fel.Enqueue(new SimulationEvent(3, 5.25, SimulationEventType.Arrival, customerId: 3));

        Assert.Equal(2.0, fel.DequeueNext().ScheduledTime);
        Assert.Equal(5.25, fel.DequeueNext().ScheduledTime);
        Assert.Equal(10.5, fel.DequeueNext().ScheduledTime);
        Assert.True(fel.IsEmpty);
    }

    [Fact]
    public void FutureEventList_EqualTimestamps_UsesTypePrecedenceThenSequenceNumber()
    {
        var fel = new FutureEventList();

        fel.Enqueue(new SimulationEvent(sequenceNumber: 10, scheduledTime: 5.0, SimulationEventType.Departure, customerId: 1, serverId: 1));
        fel.Enqueue(new SimulationEvent(sequenceNumber: 2, scheduledTime: 5.0, SimulationEventType.Arrival, customerId: 2));
        fel.Enqueue(new SimulationEvent(sequenceNumber: 7, scheduledTime: 5.0, SimulationEventType.SimulationEnd));

        Assert.Equal(10, fel.DequeueNext().SequenceNumber);
        Assert.Equal(7, fel.DequeueNext().SequenceNumber);
        Assert.Equal(2, fel.DequeueNext().SequenceNumber);
    }

    [Fact]
    public void FutureEventList_DuplicateSequenceIsRejectedAcrossTimestamps()
    {
        var fel = new FutureEventList();
        fel.Enqueue(new SimulationEvent(1, 1.0, SimulationEventType.Arrival));

        Assert.Throws<InvalidOperationException>(() =>
            fel.Enqueue(new SimulationEvent(1, 2.0, SimulationEventType.Arrival)));
    }

    [Fact]
    public void FutureEventList_EmptyPeekReturnsNullAndDequeueThrows()
    {
        var fel = new FutureEventList();

        Assert.Null(fel.PeekNext());
        Assert.Throws<InvalidOperationException>(() => fel.DequeueNext());
    }

    [Fact]
    public void FutureEventList_RemoveWhere_RemovesMatchingDepartureEvent()
    {
        var fel = new FutureEventList();

        fel.Enqueue(new SimulationEvent(1, 4.0, SimulationEventType.Departure, customerId: 1, serverId: 1));
        fel.Enqueue(new SimulationEvent(2, 6.0, SimulationEventType.Arrival, customerId: 2));

        bool removed = fel.RemoveWhere(e => e.EventType == SimulationEventType.Departure && e.CustomerId == 1);

        Assert.True(removed);
        Assert.Equal(1, fel.Count);
        Assert.Equal(SimulationEventType.Arrival, fel.PeekNext()!.EventType);
    }
}

