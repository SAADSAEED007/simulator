using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Random;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Tests;

public sealed class MultiServerStochasticTests
{
    [Fact]
    public void StochasticMultiServerModelsMatchIndependentFcfsOracleAndRepeatBySeed()
    {
        SimulationConfiguration[] configurations =
        [
            Config(QueueingModelType.MMC,2,11,new(){DistributionType=DistributionType.Exponential,Rate=1.2},new(){DistributionType=DistributionType.Exponential,Rate=1.5}),
            Config(QueueingModelType.MGC,2,12,new(){DistributionType=DistributionType.Exponential,Rate=1.2},new(){DistributionType=DistributionType.Uniform,Minimum=.5,Maximum=1.5}),
            Config(QueueingModelType.GGC,3,13,new(){DistributionType=DistributionType.Gamma,Mean=1,Variance=.5},new(){DistributionType=DistributionType.Uniform,Minimum=.5,Maximum=1.5})
        ];
        foreach (SimulationConfiguration config in configurations)
        {
            SimulationStatistics a=Run(config), b=Run(config);
            Assert.Equal(250,a.TotalArrivals);
            Assert.Equal(a.CustomerResults,b.CustomerResults);
            Assert.Equal(a.GanttSegments,b.GanttSegments);
            Assert.Equal(a.ServerResults.Select(x=>(x.ServerId,x.CompletedCustomers,x.BusyTime,x.IdleTime,x.Utilization,x.IsBusyAtObservationEnd)),
                b.ServerResults.Select(x=>(x.ServerId,x.CompletedCustomers,x.BusyTime,x.IdleTime,x.Utilization,x.IsBusyAtObservationEnd)));
            Assert.Equal(a.ServerResults.SelectMany(x=>x.ServiceSegments),b.ServerResults.SelectMany(x=>x.ServiceSegments));
            Assert.Equal(a.OverallCapacityUtilization,b.OverallCapacityUtilization,12);
            AssertOracle(a.CustomerResults);
            Assert.Equal(config.ServerCount,a.ServerResults.Count);
            Assert.True(a.ServerResults.All(s=>s.BusyTime>=0 && s.IdleTime>=0 && s.Utilization is >=0 and <=1));
            Assert.Equal(a.ObservedBusyTime,a.ServerResults.Sum(s=>s.BusyTime),8);
            Assert.Equal(config.ServerCount*a.TotalSimulationTime-a.ObservedBusyTime,a.ObservedIdleTime,8);
            foreach(var group in a.GanttSegments.GroupBy(s=>s.ServerId))
            {
                var ordered=group.OrderBy(s=>s.StartTime).ToArray();
                for(int i=1;i<ordered.Length;i++) Assert.True(ordered[i-1].EndTime<=ordered[i].StartTime);
            }
        }
    }

    [Theory]
    [InlineData(QueueingModelType.MM1,QueueingModelType.MMC,"exp","exp")]
    [InlineData(QueueingModelType.MG1,QueueingModelType.MGC,"exp","uniform")]
    [InlineData(QueueingModelType.GG1,QueueingModelType.GGC,"gamma","uniform")]
    public void MultiServerModelWithOneServerMatchesSingleServer(QueueingModelType one,QueueingModelType many,string arrivals,string service)
    {
        DistributionConfiguration arrival=arrivals=="exp"?new(){DistributionType=DistributionType.Exponential,Rate=1.3}:new(){DistributionType=DistributionType.Gamma,Mean=1,Variance=.4};
        DistributionConfiguration svc=service=="exp"?new(){DistributionType=DistributionType.Exponential,Rate=1.7}:new(){DistributionType=DistributionType.Uniform,Minimum=.2,Maximum=.8};
        SimulationStatistics a=Run(Config(one,1,71,arrival,svc)),b=Run(Config(many,1,71,arrival,svc));
        Assert.Equal(a.CustomerResults,b.CustomerResults);
        Assert.Equal(a.GanttSegments,b.GanttSegments);
        Assert.Equal(a.TimeWeightedAverageQueueLength,b.TimeWeightedAverageQueueLength,12);
        Assert.Equal(a.TimeWeightedAverageNumberInSystem,b.TimeWeightedAverageNumberInSystem,12);
        Assert.Equal(a.ServerResults.Select(x=>(x.ServerId,x.CompletedCustomers,x.BusyTime,x.IdleTime,x.Utilization,x.IsBusyAtObservationEnd)),
            b.ServerResults.Select(x=>(x.ServerId,x.CompletedCustomers,x.BusyTime,x.IdleTime,x.Utilization,x.IsBusyAtObservationEnd)));
        Assert.Equal(a.ServerResults.SelectMany(x=>x.ServiceSegments),b.ServerResults.SelectMany(x=>x.ServiceSegments));
    }

    [Fact]
    public void ErlangCReferenceMatchesCourseMmc3Values()
    {
        var r=ErlangC(12,6,3);
        Assert.Equal(2.0/3,r.Rho,12);
        Assert.Equal(1.0/9,r.P0,12);
        Assert.Equal(4.0/9,r.PWait,12);
        Assert.Equal(2.0/27,r.WqHours,12);
        Assert.Equal(13.0/54,r.WHours,12);
        Assert.Equal(8.0/9,r.Lq,12);
        Assert.Equal(26.0/9,r.L,12);
    }

    [Fact]
    public void Mmc3_LongRunReplicationsAreConsistentWithErlangC()
    {
        // Three independent streams. Discard the first 10% of arrivals as warm-up;
        // drain to the final admitted departure and estimate customer averages on retained customers.
        const int n=5000, warmup=500;
        double[] wq=new double[3], system=new double[3], pw=new double[3], fullPw=new double[3], util=new double[3];
        double[] arrivalsMean=new double[3], serviceMean=new double[3], lq=new double[3], l=new double[3], allBusy=new double[3];
        double lambda=12,mu=6; var theory=ErlangC(lambda,mu,3);
        for(int rep=0;rep<3;rep++)
        {
            var config=Config(QueueingModelType.MMC,3,8100+rep,
                new(){DistributionType=DistributionType.Exponential,Rate=lambda},
                new(){DistributionType=DistributionType.Exponential,Rate=mu}, n);
            var engine=Create(config); engine.Initialize(config); SimulationStatistics s=engine.RunToCompletion();
            var kept=s.CustomerResults.Skip(warmup).ToArray();
            wq[rep]=kept.Average(c=>c.WaitingTime!.Value);
            system[rep]=kept.Average(c=>c.TurnaroundTime!.Value);
            pw[rep]=(double)kept.Count(c=>c.FirstServiceStartTime!.Value>c.ArrivalTime)/kept.Length;
            util[rep]=s.OverallCapacityUtilization;
            arrivalsMean[rep]=s.CustomerResults.Where(c=>c.InterarrivalTime.HasValue).Average(c=>c.InterarrivalTime!.Value);
            serviceMean[rep]=s.CustomerResults.Average(c=>c.RequiredServiceDuration);
            lq[rep]=s.TimeWeightedAverageQueueLength;
            l[rep]=s.TimeWeightedAverageNumberInSystem;
            allBusy[rep]=IndependentAllBusyFraction(s.GanttSegments,3,s.TotalSimulationTime);
            Assert.Equal(allBusy[rep],s.ProbabilityAllServersBusy,9);
            AssertOracle(s.CustomerResults);
            fullPw[rep]=(double)s.CustomerResults.Count(c=>c.FirstServiceStartTime!.Value>c.ArrivalTime)/n;
            Assert.Equal(fullPw[rep],s.ProbabilityAnArrivalWaited,12);
        }
        // Broad predeclared rep-level tolerance accommodates correlated queue observations and finite warm-up/drain effects.
        Assert.InRange(wq.Average(),theory.WqHours-.02,theory.WqHours+.02);
        Assert.InRange(system.Average(),theory.WHours-.025,theory.WHours+.025);
        Assert.True(Math.Abs(pw.Average()-theory.PWait)<.06,
            $"P(wait)={pw.Average():F5}, Wq={wq.Average():F5}h, W={system.Average():F5}h, utilization={util.Average():F5}; expected P(wait)={theory.PWait:F5}, lambda={lambda}, mu={mu}, C=3.");
        Assert.InRange(util.Average(),2.0/3-.025,2.0/3+.025);
        Assert.InRange(arrivalsMean.Average(),1.0/lambda-.01,1.0/lambda+.01);
        Assert.InRange(serviceMean.Average(),1.0/mu-.015,1.0/mu+.015);
        Assert.InRange(lq.Average(),theory.Lq-.2,theory.Lq+.2);
        Assert.InRange(l.Average(),theory.L-.3,theory.L+.3);
        Assert.True(Math.Abs(allBusy.Average()-theory.PWait)<.06,
            $"All-busy time fraction={allBusy.Average():F5}, versus Erlang-C P(wait)={theory.PWait:F5}.");
        Console.WriteLine($"M/M/3 n={n}, warmup={warmup} arrivals: sampled interarrival={arrivalsMean.Average():F6}h (theory {1/lambda:F6}), service={serviceMean.Average():F6}h (theory {1/mu:F6}); cohort Pwait={pw.Average():F5}, production full-run Pwait={fullPw.Average():F5} (theory {theory.PWait:F5}), all-busy={allBusy.Average():F5}, utilization={util.Average():F5} (theory {theory.Rho:F5}), Wq={wq.Average():F5}h (theory {theory.WqHours:F5}), W={system.Average():F5}h (theory {theory.WHours:F5}), Lq={lq.Average():F5} (theory {theory.Lq:F5}), L={l.Average():F5} (theory {theory.L:F5}).");
    }

    [Fact]
    public void PositiveTruncatedNormalMomentsMatchIndependentNumericalReference()
    {
        var moments=new NormalSampler(8,5).Moments;
        Assert.Equal(8.58676,moments.Mean,4);
        Assert.Equal(19.96,moments.Variance,1);
        var stream=new SeededRandomSource(4321); var sampler=new NormalSampler(8,5);
        double[] sample=Enumerable.Range(0,100000).Select(_=>sampler.Sample(stream)).ToArray();
        Assert.InRange(sample.Average(),moments.Mean-.12,moments.Mean+.12);
        double variance=sample.Select(x=>(x-sample.Average())*(x-sample.Average())).Average();
        Assert.InRange(variance,moments.Variance-.35,moments.Variance+.35);
    }

    private static SimulationConfiguration Config(QueueingModelType model,int c,int seed,DistributionConfiguration a,DistributionConfiguration s,int count=250)=>new()
    {ModelType=model,ServerCount=c,RandomSeed=seed,FirstArrivalAtTimeZero=false,MaxCustomers=count,MaxSimulationTime=null,ArrivalDistribution=a,ServiceDistribution=s};
    private static DiscreteEventSimulationEngine Create(SimulationConfiguration c)=>new(new SimulationClock(),new FutureEventList(),new CustomerQueue(),new ServerPool(),new StatisticsCollector());
    private static SimulationStatistics Run(SimulationConfiguration c){var e=Create(c);e.Initialize(c);return e.RunToCompletion();}
    private static void AssertOracle(IReadOnlyList<CustomerResult> customers)
    {
        int cServerCount=customers.Select(x=>x.AssignedServerId??0).DefaultIfEmpty().Max();
        double[] available=new double[cServerCount];
        foreach(CustomerResult customer in customers.OrderBy(x=>x.ArrivalTime).ThenBy(x=>x.Id))
        {
            int[] idle=Enumerable.Range(0,available.Length).Where(i=>available[i]<=customer.ArrivalTime).ToArray();
            int[] candidates;
            double earliest;
            int id;
            if(idle.Length>0)
            {
                id=idle.Min();
                candidates=[id];
                earliest=customer.ArrivalTime;
            }
            else
            {
                earliest=available.Min();
                candidates=Enumerable.Range(0,available.Length).Where(i=>available[i]==earliest).ToArray();
                id=customer.AssignedServerId!.Value-1;
                Assert.Contains(id,candidates);
            }
            double start=Math.Max(customer.ArrivalTime,earliest),depart=start+customer.RequiredServiceDuration;
            if(candidates.Length==1) Assert.Equal(candidates[0]+1,customer.AssignedServerId);
            Assert.Equal(start,customer.FirstServiceStartTime!.Value,9); Assert.Equal(depart,customer.DepartureTime!.Value,9);
            available[id]=depart;
        }
    }
    private static double IndependentAllBusyFraction(IReadOnlyList<GanttSegment> segments,int servers,double horizon)
    {
        double[] edges=segments.SelectMany(x=>new[]{Math.Clamp(x.StartTime,0,horizon),Math.Clamp(x.EndTime,0,horizon)})
            .Append(0).Append(horizon).Distinct().Order().ToArray();
        double area=0;
        for(int i=1;i<edges.Length;i++)
        {
            double midpoint=(edges[i-1]+edges[i])/2;
            int busy=segments.Where(x=>x.StartTime<=midpoint&&x.EndTime>midpoint).Select(x=>x.ServerId).Distinct().Count();
            if(busy==servers) area+=edges[i]-edges[i-1];
        }
        return horizon>0?area/horizon:0;
    }
    private static (double Rho,double P0,double PWait,double WqHours,double WHours,double Lq,double L) ErlangC(double lambda,double mu,int c)
    {
        double a=lambda/mu,rho=a/c; Assert.True(lambda>0&&mu>0&&c>0&&rho<1);
        double term=1,sum=1; for(int n=1;n<c;n++){term*=a/n;sum+=term;}
        double tail=term*a/c/(1-rho); double p0=1/(sum+tail),pw=tail*p0;
        double wq=pw/(c*mu-lambda),w=wq+1/mu;
        return(rho,p0,pw,wq,w,lambda*wq,lambda*w);
    }
}
