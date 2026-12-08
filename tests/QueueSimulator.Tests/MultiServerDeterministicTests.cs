using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class MultiServerDeterministicTests
{
    [Fact]
    public void ScenarioA_TwoServerManualInputMatchesIndependentFcfsOracle()
    {
        VerifyScenario(
            2,
            [new(1,0,4),new(2,0,3),new(3,1,4),new(4,2,2),new(5,3,1),new(6,7,2),new(7,7,1)],
            [new(1,1,0,0,4),new(2,2,0,0,3),new(3,2,1,3,7),new(4,1,2,4,6),new(5,1,3,6,7),new(6,1,7,7,9),new(7,2,7,7,8)],
            horizon:9, expectedWait:7, expectedTurnaroundSum:24, expectedQueueArea:7,
            expectedSystemArea:24, expectedBusy:17, expectedIdle:1, expectedPWait:3.0/7,
            expectedUtilization:17.0/18, expectedMeanBusy:17.0/9);
    }

    [Fact]
    public void ScenarioB_WaitingCustomersDispatchBeforeSameTimeArrival()
    {
        VerifyScenario(
            2,
            [new(1,0,4),new(2,0,4),new(3,1,3),new(4,2,1),new(5,4,2)],
            [new(1,1,0,0,4),new(2,2,0,0,4),new(3,1,1,4,7),new(4,2,2,4,5),new(5,2,4,5,7)],
            horizon:7, expectedWait:6, expectedTurnaroundSum:20, expectedQueueArea:6,
            expectedSystemArea:20, expectedBusy:14, expectedIdle:0, expectedPWait:3.0/5,
            expectedUtilization:1, expectedMeanBusy:2);
    }

    [Fact]
    public void ScenarioC_HorizonClipsBusyServersAndPreservesUnfinishedCustomers()
    {
        SimulationStatistics s = Run(2,
            [new(1,0,5),new(2,0,2),new(3,1,6),new(4,3,2),new(5,5,1)], horizon:5);
        Assert.Equal(4, s.TotalArrivals);
        Assert.Equal(2, s.CompletedCustomers);
        Assert.Equal(5, s.TotalSimulationTime, 8);
        Assert.Equal(10, s.ObservedBusyTime, 8);
        Assert.Equal(1, s.CustomerResults.Count(x => x.Status != CustomerStatus.Completed && x.FirstServiceStartTime.HasValue));
        Assert.Equal(1, s.CustomerResults.Count(x => x.Status != CustomerStatus.Completed && !x.FirstServiceStartTime.HasValue));
        Assert.Equal(3, s.GanttSegments.Where(x => x.WasTruncated).Sum(x => x.Duration), 8);
        Assert.Equal(.6, s.TimeWeightedAverageQueueLength, 8);
        Assert.Equal(2.6, s.TimeWeightedAverageNumberInSystem, 8);
        Assert.Equal(.4, s.Throughput, 8);
        Assert.Equal(.5, s.ProbabilityAnArrivalWaited, 8);
        Assert.All(s.ServerResults, x => Assert.InRange(x.Utilization, 0, 1));
    }

    [Fact]
    public void ScenarioD_IdleConfiguredServersAppearInImmutableResults()
    {
        SimulationStatistics s = Run(3,[new(1,2,2),new(2,6,1)],horizon:10);
        Assert.Equal(3, s.ServerResults.Count);
        Assert.Equal([3,0,0],s.ServerResults.Select(x=>x.BusyTime));
        Assert.Equal([7,10,10],s.ServerResults.Select(x=>x.IdleTime));
        Assert.Equal([.3,0,0],s.ServerResults.Select(x=>x.Utilization));
        Assert.Equal(.1,s.OverallCapacityUtilization,8);
        Assert.Equal(.3,s.MeanBusyServers,8);
        Assert.Equal(0,s.TimeWeightedAverageQueueLength,8);
        Assert.Equal(.3,s.TimeWeightedAverageNumberInSystem,8);
        ServerResult prior=s.ServerResults[0];
        Run(3,[new(1,0,1)]);
        Assert.Equal(3,prior.BusyTime);
    }

    [Fact]
    public void ScenarioE_OverloadedTwoServerFiniteRunMatchesOracle()
    {
        VerifyScenario(2,Enumerable.Range(0,5).Select(i=>new ManualCustomerRecord(i+1,i,3)).ToArray(),
            [new(1,1,0,0,3),new(2,2,1,1,4),new(3,1,2,3,6),new(4,2,3,4,7),new(5,1,4,6,9)],
            horizon:9, expectedWait:4, expectedTurnaroundSum:19, expectedQueueArea:4,
            expectedSystemArea:19, expectedBusy:15, expectedIdle:3, expectedPWait:3.0/5,
            expectedUtilization:15.0/18, expectedMeanBusy:15.0/9);
    }

    private static void VerifyScenario(int servers, ManualCustomerRecord[] input, Expected[] expected,
        double horizon, double expectedWait, double expectedTurnaroundSum, double expectedQueueArea,
        double expectedSystemArea, double expectedBusy, double expectedIdle, double expectedPWait,
        double expectedUtilization, double expectedMeanBusy)
    {
        SimulationStatistics s=Run(servers,input,horizon);
        Expected[] oracle=Oracle(input,servers);
        Assert.Equal(expected.Length,oracle.Length);
        foreach(Expected e in expected)
        {
            Expected o=oracle.Single(x=>x.Id==e.Id);
            Assert.Equal(e,o);
        }
        foreach(CustomerResult c in s.CustomerResults.Where(c=>c.DepartureTime.HasValue))
        {
            Expected o=oracle.Single(x=>x.Id==c.Id);
            Assert.Equal(o.Server,c.AssignedServerId);
            Assert.Equal(o.Start,c.FirstServiceStartTime!.Value,8);
            Assert.Equal(o.Departure,c.DepartureTime!.Value,8);
            Assert.Equal(o.Start-o.Arrival,c.WaitingTime!.Value,8);
            Assert.Equal(o.Departure-o.Arrival,c.TurnaroundTime!.Value,8);
        }
        Assert.Equal(expectedWait,s.CustomerResults.Where(c=>c.WaitingTime.HasValue).Sum(c=>c.WaitingTime!.Value),8);
        Assert.Equal(expectedTurnaroundSum,s.CustomerResults.Where(c=>c.TurnaroundTime.HasValue).Sum(c=>c.TurnaroundTime!.Value),8);
        Assert.Equal(expectedQueueArea,s.TimeWeightedAverageQueueLength*horizon,8);
        Assert.Equal(expectedSystemArea,s.TimeWeightedAverageNumberInSystem*horizon,8);
        Assert.Equal(expectedBusy,s.ObservedBusyTime,8);
        Assert.Equal(expectedIdle,s.ObservedIdleTime,8);
        Assert.Equal(expectedPWait,s.ProbabilityAnArrivalWaited,8);
        Assert.Equal(expectedUtilization,s.OverallCapacityUtilization,8);
        Assert.Equal(expectedMeanBusy,s.MeanBusyServers,8);
        Assert.Equal(s.TimeWeightedAverageNumberInSystem*horizon,
            s.TimeWeightedAverageQueueLength*horizon+s.ObservedBusyTime,8);
        Assert.Equal(s.TotalArrivals,s.CompletedCustomers+s.CustomerResults.Count(c=>c.Status!=CustomerStatus.Completed&&c.FirstServiceStartTime.HasValue)
            +s.CustomerResults.Count(c=>c.Status!=CustomerStatus.Completed&&!c.FirstServiceStartTime.HasValue));
        foreach(IGrouping<int,GanttSegment> g in s.GanttSegments.GroupBy(x=>x.ServerId))
        {
            GanttSegment[] ordered=g.OrderBy(x=>x.StartTime).ToArray();
            for(int i=1;i<ordered.Length;i++) Assert.True(ordered[i-1].EndTime<=ordered[i].StartTime);
        }
        Assert.Equal(s.CustomerResults.Count(c=>c.Status==CustomerStatus.Completed),
            s.GanttSegments.Where(x=>!x.WasPreempted&&!x.WasTruncated).Select(x=>x.CustomerId).Distinct().Count());
    }

    private static SimulationStatistics Run(int servers,IEnumerable<ManualCustomerRecord> customers,double? horizon=null)
    {
        var engine=new DiscreteEventSimulationEngine(new SimulationClock(),new FutureEventList(),new CustomerQueue(),new ServerPool(),new StatisticsCollector());
        engine.Initialize(new SimulationConfiguration{ModelType=QueueingModelType.GGC,ServerCount=servers,
            ManualCustomers=new ManualCustomerDataset(customers),MaxSimulationTime=horizon,MaxCustomers=null,
            ArrivalDistribution=new(){DistributionType=DistributionType.Deterministic,Mean=1},
            ServiceDistribution=new(){DistributionType=DistributionType.Deterministic,Mean=1}});
        return engine.RunToCompletion();
    }

    // Independent list-scheduling oracle: pick an idle server by ID, else earliest availability then ID.
    private static Expected[] Oracle(IReadOnlyList<ManualCustomerRecord> customers,int count)
    {
        double[] available=new double[count];
        var results=new List<Expected>();
        foreach(ManualCustomerRecord c in customers)
        {
            int server=Enumerable.Range(0,count).Where(i=>available[i]<=c.ArrivalTime)
                .DefaultIfEmpty(-1).OrderBy(i=>i<0?double.PositiveInfinity:available[i]).ThenBy(i=>i<0?int.MaxValue:i).First();
            if(server<0) server=Enumerable.Range(0,count).OrderBy(i=>available[i]).ThenBy(i=>i).First();
            double start=Math.Max(c.ArrivalTime,available[server]);
            double departure=start+c.ServiceDuration;
            results.Add(new Expected(c.Id,server+1,c.ArrivalTime,start,departure));
            available[server]=departure;
        }
        return results.ToArray();
    }

    private sealed record Expected(int Id,int Server,double Arrival,double Start,double Departure);
}
