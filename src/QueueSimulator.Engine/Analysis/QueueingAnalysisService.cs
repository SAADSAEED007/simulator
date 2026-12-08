using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Random;

namespace QueueSimulator.Engine.Analysis;

/// <summary>Steady-state formulas and documented approximations; this service never executes the DES.</summary>
public sealed class QueueingAnalysisService : IQueueingAnalysisService
{
    public QueueingAnalysisResult Analyze(SimulationConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        configuration.ValidateForAnalysis();
        if (configuration.ManualCustomers is not null)
        {
            return ManualDatasetAnalysisUnavailable(configuration);
        }
        ValidateAnalyticalModelCompatibility(configuration);

        DistributionMoments a = DistributionSamplerFactory.Create(configuration.ArrivalDistribution).Moments;
        DistributionMoments s = DistributionSamplerFactory.Create(configuration.ServiceDistribution).Moments;
        ValidateMoments(a, nameof(configuration.ArrivalDistribution));
        ValidateMoments(s, nameof(configuration.ServiceDistribution));

        int c = configuration.ServerCount;
        double offeredBusyServers = s.Mean / a.Mean;
        double rho = offeredBusyServers / c;
        QueueStabilityStatus stability = offeredBusyServers < c
            ? QueueStabilityStatus.Stable
            : offeredBusyServers == c ? QueueStabilityStatus.Critical : QueueStabilityStatus.Overloaded;
        double lambda = 1 / a.Mean;
        double mu = 1 / s.Mean;
        double capacity = mu * c;
        double ca2 = SquaredCoefficient(a);
        double cs2 = SquaredCoefficient(s);
        bool truncatedNormalMoments = configuration.ArrivalDistribution.DistributionType == DistributionType.Normal ||
            configuration.ServiceDistribution.DistributionType == DistributionType.Normal;

        const string priorityTheoryLimitation = "Steady-state priority formulas are implemented only for stochastic M/M/1; this configured priority model is simulation-only for waiting, queue, and system-population metrics.";
        var assumptions = new List<string>
        {
            "Steady-state, lossless queue with independent interarrival and service durations as configured.",
            "All rates and durations use the same time unit as the distribution configurations.",
            "Analytical results use the effective moments reported by the configured samplers."
        };
        if (configuration.Discipline == SchedulingDiscipline.PreemptivePriority)
        {
            assumptions.Add(configuration.ModelType == QueueingModelType.MM1
                ? "M/M/1 priority analysis assumes Poisson arrivals, identical exponential service by class, independent configured class assignment, preemptive-resume, and FIFO within each class."
                : priorityTheoryLimitation);
        }
        if (truncatedNormalMoments)
        {
            assumptions.Add("Positive-truncated Normal moments come from the sampler's numerical moment approximation; results depending on them are classified as approximate.");
        }

        string method;
        QueueingAnalysisMetric p0;
        QueueingAnalysisMetric pWait;
        QueueingAnalysisMetric wq;
        QueueingAnalysisMetric w;
        QueueingAnalysisMetric lq;
        QueueingAnalysisMetric l;
        bool priorityTheoryUnavailable = configuration.Discipline == SchedulingDiscipline.PreemptivePriority &&
            configuration.ModelType != QueueingModelType.MM1;

        if (stability != QueueStabilityStatus.Stable)
        {
            string reason = stability == QueueStabilityStatus.Critical
                ? "Critical load has no finite stationary queue-length or waiting-time means."
                : "Overloaded traffic has no finite lossless steady-state queueing metrics.";
            assumptions.Add(reason);
            method = "Stability assessment; steady-state queue metrics unavailable";
            p0 = pWait = wq = w = lq = l = QueueingAnalysisMetric.NoFiniteSteadyState(reason);
        }
        else if (priorityTheoryUnavailable)
        {
            assumptions.Add(priorityTheoryLimitation);
            method = "Priority simulation; steady-state priority theory unavailable for this model";
            p0 = c == 1
                ? ApplyMomentClassification(SafeMetric(1 - rho, AnalysisValueStatus.Exact,
                    "For a stable work-conserving single-server system, empty probability is one minus utilization; priority discipline does not change the busy fraction."), truncatedNormalMoments)
                : QueueingAnalysisMetric.Unavailable(priorityTheoryLimitation);
            pWait = wq = QueueingAnalysisMetric.Unavailable(priorityTheoryLimitation);
            w = lq = l = QueueingAnalysisMetric.Unavailable(priorityTheoryLimitation);
        }
        else
        {
            (method, p0, pWait, wq) = CalculateStable(configuration, a, s, rho, ca2, cs2, assumptions);
            w = Derive(wq, value => value + s.Mean, "Mean turnaround includes total waiting plus one full service requirement.");
            lq = Derive(wq, value => value / a.Mean);
            l = Derive(w, value => value / a.Mean);
        }

        QueueingAnalysisMetric expectedBusy = stability == QueueStabilityStatus.Stable
            ? SafeMetric(offeredBusyServers, AnalysisValueStatus.Exact, "Lambda times mean service duration for a stable lossless system.")
            : QueueingAnalysisMetric.NoFiniteSteadyState("No lossless stationary busy-server mean exists without a stable steady state.");

        bool geometric = stability == QueueStabilityStatus.Stable &&
            (configuration.ModelType == QueueingModelType.MM1 || configuration.ModelType == QueueingModelType.MMC && c == 1);
        IReadOnlyList<PriorityClassAnalysisResult> priorityResults = [];
        AnalysisValueStatus priorityStatus = AnalysisValueStatus.Unavailable;
        if (configuration.Discipline == SchedulingDiscipline.PreemptivePriority)
        {
            if (configuration.ManualCustomers is not null)
            {
                assumptions.Add("Priority-class steady-state theory is unavailable for a finite manual customer dataset.");
            }
            else if (stability == QueueStabilityStatus.Stable && configuration.ModelType == QueueingModelType.MM1)
            {
                priorityResults = AnalyzePriorityClasses(configuration, a.Mean, s.Mean, rho);
                priorityStatus = AnalysisValueStatus.Exact;
            }
            else if (configuration.ModelType == QueueingModelType.MM1)
            {
                priorityResults = configuration.PriorityProbabilities.OrderBy(p => p.Key)
                    .Select(p => UnstablePriorityClass(p.Key, p.Value, lambda)).ToList().AsReadOnly();
                priorityStatus = AnalysisValueStatus.NoFiniteSteadyState;
            }
            else if (stability == QueueStabilityStatus.Stable)
            {
                assumptions.Add(priorityTheoryLimitation);
            }
            else
            {
                assumptions.Add("No finite steady-state priority-class metrics exist under critical or overloaded offered traffic.");
                priorityStatus = AnalysisValueStatus.NoFiniteSteadyState;
            }
        }

        return new QueueingAnalysisResult
        {
            ModelType = configuration.ModelType,
            Discipline = configuration.Discipline,
            Stability = stability,
            ServerCount = c,
            ArrivalRate = ApplyMomentClassification(SafeMetric(lambda, AnalysisValueStatus.Exact), configuration.ArrivalDistribution.DistributionType == DistributionType.Normal),
            ServiceRatePerServer = ApplyMomentClassification(SafeMetric(mu, AnalysisValueStatus.Exact), configuration.ServiceDistribution.DistributionType == DistributionType.Normal),
            TotalServiceCapacity = ApplyMomentClassification(SafeMetric(capacity, AnalysisValueStatus.Exact), truncatedNormalMoments),
            MeanInterarrivalTime = ApplyMomentClassification(SafeMetric(a.Mean, AnalysisValueStatus.Exact), configuration.ArrivalDistribution.DistributionType == DistributionType.Normal),
            MeanServiceTime = ApplyMomentClassification(SafeMetric(s.Mean, AnalysisValueStatus.Exact), configuration.ServiceDistribution.DistributionType == DistributionType.Normal),
            ArrivalVariance = ApplyMomentClassification(SafeMetric(a.Variance, AnalysisValueStatus.Exact), configuration.ArrivalDistribution.DistributionType == DistributionType.Normal),
            ServiceVariance = ApplyMomentClassification(SafeMetric(s.Variance, AnalysisValueStatus.Exact), configuration.ServiceDistribution.DistributionType == DistributionType.Normal),
            ArrivalSquaredCoefficientOfVariation = ApplyMomentClassification(SafeMetric(ca2, AnalysisValueStatus.Exact), configuration.ArrivalDistribution.DistributionType == DistributionType.Normal),
            ServiceSquaredCoefficientOfVariation = ApplyMomentClassification(SafeMetric(cs2, AnalysisValueStatus.Exact), configuration.ServiceDistribution.DistributionType == DistributionType.Normal),
            TrafficIntensity = ApplyMomentClassification(SafeMetric(rho, AnalysisValueStatus.Exact), truncatedNormalMoments),
            ProbabilitySystemEmpty = ApplyMomentClassification(p0, truncatedNormalMoments),
            ProbabilityOfWaiting = ApplyMomentClassification(pWait, truncatedNormalMoments),
            MeanWaitingTime = ApplyMomentClassification(wq, truncatedNormalMoments),
            MeanTurnaroundTime = ApplyMomentClassification(w, truncatedNormalMoments),
            MeanQueueLength = ApplyMomentClassification(lq, truncatedNormalMoments),
            MeanNumberInSystem = ApplyMomentClassification(l, truncatedNormalMoments),
            ExpectedBusyServers = ApplyMomentClassification(expectedBusy, truncatedNormalMoments),
            MethodName = method,
            AssumptionsAndLimitations = assumptions.AsReadOnly(),
            PriorityClasses = priorityResults,
            PriorityClassAnalysisStatus = priorityStatus,
            HasGeometricStationarySystemSize = geometric
        };
    }

    private static void ValidateAnalyticalModelCompatibility(SimulationConfiguration configuration)
    {
        if (configuration.Discipline == SchedulingDiscipline.NonPreemptivePriority)
        {
            throw new NotSupportedException("The current analytical module does not define non-preemptive priority formulas.");
        }
        bool arrivalIsExponential = configuration.ArrivalDistribution.DistributionType == DistributionType.Exponential;
        bool serviceIsExponential = configuration.ServiceDistribution.DistributionType == DistributionType.Exponential;
        if ((configuration.ModelType is QueueingModelType.MM1 or QueueingModelType.MMC) &&
            (!arrivalIsExponential || !serviceIsExponential))
        {
            throw new ArgumentException($"{configuration.ModelType} analytical theory requires exponential interarrivals and service.", nameof(configuration));
        }
        if ((configuration.ModelType is QueueingModelType.MG1 or QueueingModelType.MGC) && !arrivalIsExponential)
        {
            throw new ArgumentException($"{configuration.ModelType} analytical theory requires exponential interarrivals.", nameof(configuration));
        }
    }

    private static QueueingAnalysisResult ManualDatasetAnalysisUnavailable(SimulationConfiguration configuration)
    {
        const string note = "Steady-state stochastic theory is unavailable for a finite manual customer dataset.";
        QueueingAnalysisMetric unavailable = QueueingAnalysisMetric.Unavailable(note);
        return new QueueingAnalysisResult
        {
            ModelType = configuration.ModelType,
            Discipline = configuration.Discipline,
            Stability = QueueStabilityStatus.Unavailable,
            ServerCount = configuration.ServerCount,
            ArrivalRate = unavailable,
            ServiceRatePerServer = unavailable,
            TotalServiceCapacity = unavailable,
            MeanInterarrivalTime = unavailable,
            MeanServiceTime = unavailable,
            ArrivalVariance = unavailable,
            ServiceVariance = unavailable,
            ArrivalSquaredCoefficientOfVariation = unavailable,
            ServiceSquaredCoefficientOfVariation = unavailable,
            TrafficIntensity = unavailable,
            ProbabilitySystemEmpty = unavailable,
            ProbabilityOfWaiting = unavailable,
            MeanWaitingTime = unavailable,
            MeanTurnaroundTime = unavailable,
            MeanQueueLength = unavailable,
            MeanNumberInSystem = unavailable,
            ExpectedBusyServers = unavailable,
            MethodName = "Finite manual dataset; stochastic steady-state analysis unavailable",
            AssumptionsAndLimitations = [note],
            PriorityClasses = [],
            PriorityClassAnalysisStatus = AnalysisValueStatus.Unavailable,
            HasGeometricStationarySystemSize = false
        };
    }

    public SimulationTheoryComparison Compare(
        SimulationStatistics simulation,
        QueueingAnalysisResult analysis,
        string? observationDefinition = null)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(analysis);
        string timeWindow = observationDefinition ??
            $"Time-weighted over [0, {simulation.TotalSimulationTime:R}] simulation time units; includes the configured initialization and termination behavior.";
        string cohort = "Completed customers in this finite run; unfinished customers are excluded from customer averages.";
        var rows = new List<AnalysisMetricComparison>();

        Add("Mean total waiting time", simulation.CompletedCustomers > 0 ? simulation.AverageWaitingTime : null,
            analysis.MeanWaitingTime, cohort, "Finite-run censoring, initialization bias, and sampling variation may affect the estimate.");
        Add("Mean turnaround time", simulation.CompletedCustomers > 0 ? simulation.AverageTurnaroundTime : null,
            analysis.MeanTurnaroundTime, cohort, "Finite-run censoring, initialization bias, and sampling variation may affect the estimate.");
        Add("Time-weighted mean queue length", simulation.TotalSimulationTime > 0 ? simulation.TimeWeightedAverageQueueLength : null,
            analysis.MeanQueueLength, timeWindow, "Finite-run time averages need not match completed-customer cohorts exactly.");
        Add("Time-weighted mean number in system", simulation.TotalSimulationTime > 0 ? simulation.TimeWeightedAverageNumberInSystem : null,
            analysis.MeanNumberInSystem, timeWindow, "Finite-run time averages need not match completed-customer cohorts exactly.");
        Add("Overall capacity utilization", simulation.TotalSimulationTime > 0 ? simulation.OverallCapacityUtilization : null,
            analysis.TrafficIntensity, timeWindow, "Utilization is compared with steady-state offered load; transient and drain effects remain.");
        Add("Mean busy servers", simulation.TotalSimulationTime > 0 ? simulation.MeanBusyServers : null,
            analysis.ExpectedBusyServers, timeWindow, "Finite-run mean occupancy is compared with the stable steady-state expectation.");
        Add("Probability system empty", simulation.TotalSimulationTime > 0 ? simulation.ProbabilitySystemEmpty : null,
            analysis.ProbabilitySystemEmpty, timeWindow, "Observed empty time is a finite-window fraction.");
        Add("Arrival-based initial waiting probability", simulation.TotalArrivals > 0 ? simulation.ProbabilityAnArrivalWaited : null,
            analysis.ProbabilityOfWaiting, "All admitted arrivals; this simulation metric counts delay before first service only.",
            "Not comparable to total waiting caused by later preemptions.");

        QueueingAnalysisMetric allBusyReference = analysis.ServerCount == 1
            ? analysis.TrafficIntensity
            : analysis.ProbabilityOfWaiting;
        Add("Fraction of time all servers are busy", simulation.TotalSimulationTime > 0 ? simulation.ProbabilityAllServersBusy : null,
            allBusyReference, timeWindow, "For stable M/M/C, Erlang-C probability of waiting equals the all-servers-busy time fraction.");
        Add("Throughput", simulation.TotalSimulationTime > 0 ? simulation.Throughput : null,
            analysis.ArrivalRate, timeWindow, "Finite-run arrivals and completions can differ due to horizon truncation or drain treatment.");

        if (analysis.PriorityClassAnalysisStatus == AnalysisValueStatus.Exact)
        {
            foreach (PriorityClassAnalysisResult theoryClass in analysis.PriorityClasses)
            {
                PriorityStatistics? actualClass = simulation.PriorityStatistics.FirstOrDefault(p => p.Priority == theoryClass.Priority);
                string description = $"Completed customers of priority {theoryClass.Priority}; unfinished class members are excluded.";
                Add($"Priority {theoryClass.Priority} mean total waiting time",
                    actualClass is { CompletedCustomers: > 0 } ? actualClass.AverageWaitingTime : null,
                    theoryClass.MeanTotalWaitingTime, description, "Finite-run class sample size and initialization bias apply.");
                Add($"Priority {theoryClass.Priority} mean turnaround time",
                    actualClass is { CompletedCustomers: > 0 } ? actualClass.AverageTurnaroundTime : null,
                    theoryClass.MeanTurnaroundTime, description, "Finite-run class sample size and initialization bias apply.");
            }
        }

        return new SimulationTheoryComparison(analysis.ModelType, analysis.Discipline, rows.AsReadOnly());

        void Add(string name, double? actual, QueueingAnalysisMetric reference, string definition, string? limitation)
        {
            double? signed = actual.HasValue && reference.Value.HasValue ? actual.Value - reference.Value.Value : null;
            double? absolute = signed.HasValue ? Math.Abs(signed.Value) : null;
            double? percent = null;
            string? note = limitation;
            if (absolute.HasValue && reference.Value!.Value != 0)
            {
                double calculated = 100 * absolute.Value / Math.Abs(reference.Value.Value);
                if (double.IsFinite(calculated)) percent = calculated;
                else note = string.Join(" ", new[] { limitation, "Percentage error exceeds the finite floating-point range." }.Where(x => !string.IsNullOrWhiteSpace(x)));
            }
            if (reference.Value == 0)
            {
                note = string.Join(" ", new[] { limitation, "Percentage error is undefined for a zero reference." }.Where(x => !string.IsNullOrWhiteSpace(x)));
            }
            rows.Add(new AnalysisMetricComparison(name, actual, reference.Value, signed, absolute, percent,
                reference.Status, definition, note));
        }
    }

    private static (string Method, QueueingAnalysisMetric P0, QueueingAnalysisMetric PWait, QueueingAnalysisMetric Wq)
        CalculateStable(SimulationConfiguration config, DistributionMoments a, DistributionMoments s,
            double rho, double ca2, double cs2, List<string> assumptions)
    {
        int c = config.ServerCount;
        double meanS = s.Mean;
        bool arrivalsPoisson = config.ArrivalDistribution.DistributionType == DistributionType.Exponential;
        bool serviceExponential = config.ServiceDistribution.DistributionType == DistributionType.Exponential;

        if (config.ModelType is QueueingModelType.MM1 or QueueingModelType.MMC)
        {
            if (c == 1)
            {
                double p0 = 1 - rho;
                double wq = meanS * rho / (1 - rho);
                return ("Exact M/M/1 birth-death steady state", QueueingAnalysisMetric.Exact(p0),
                    config.Discipline == SchedulingDiscipline.PreemptivePriority
                        ? QueueingAnalysisMetric.Unavailable("The aggregate probability of any initial wait is not given by the priority mean-value formulas.")
                        : QueueingAnalysisMetric.Exact(rho), QueueingAnalysisMetric.Exact(wq));
            }

            (QueueingAnalysisMetric p0m, QueueingAnalysisMetric pwm) = ErlangC(rho, c);
            QueueingAnalysisMetric wait = Derive(pwm, value => value * meanS / (c * (1 - rho)));
            return ("Exact M/M/C Erlang-C steady state", p0m, pwm, wait);
        }

        if ((config.ModelType is QueueingModelType.MG1 or QueueingModelType.MGC) && c == 1)
        {
            double wq = meanS * rho * (1 + cs2) / (2 * (1 - rho));
            return ("Exact Pollaczek–Khinchine M/G/1 mean-value formulas", QueueingAnalysisMetric.Exact(1 - rho),
                QueueingAnalysisMetric.Exact(rho), QueueingAnalysisMetric.Exact(wq));
        }

        if (config.ModelType == QueueingModelType.MG1)
        {
            double wq = meanS * rho * (1 + cs2) / (2 * (1 - rho));
            return ("Exact Pollaczek–Khinchine M/G/1 mean-value formulas", QueueingAnalysisMetric.Exact(1 - rho),
                QueueingAnalysisMetric.Exact(rho), QueueingAnalysisMetric.Exact(wq));
        }

        if (config.ModelType == QueueingModelType.GG1 || (config.ModelType == QueueingModelType.GGC && c == 1))
        {
            if (config.ArrivalDistribution.DistributionType == DistributionType.Deterministic &&
                config.ServiceDistribution.DistributionType == DistributionType.Deterministic && meanS < a.Mean)
            {
                assumptions.Add("With deterministic interarrivals and service shorter than the interarrival interval, every arrival finds the single server idle.");
                return ("Exact deterministic no-wait single-server case", QueueingAnalysisMetric.Exact(1 - rho),
                    QueueingAnalysisMetric.Exact(0), QueueingAnalysisMetric.Exact(0));
            }

            if (arrivalsPoisson)
            {
                double wq = meanS * rho * (1 + cs2) / (2 * (1 - rho));
                assumptions.Add("With exponential (Poisson) arrivals, the G/G/1 method reduces exactly to Pollaczek–Khinchine.");
                return ("Pollaczek–Khinchine exact Poisson-arrival reduction", QueueingAnalysisMetric.Exact(1 - rho),
                    QueueingAnalysisMetric.Exact(rho), QueueingAnalysisMetric.Exact(wq));
            }

            double rho2 = rho * rho;
            double denominator = 2 * (1 - rho) * (1 + rho2 * cs2);
            double lqMarchal = rho2 * (1 + cs2) * (ca2 + rho2 * cs2) / denominator;
            double wqMarchal = lqMarchal * a.Mean;
            assumptions.Add("Marchal G/G/1 mean queue and waiting values are approximations; P0=1-rho is exact for the stable work-conserving single-server queue.");
            return ("Marchal G/G/1 approximation", QueueingAnalysisMetric.Exact(1 - rho), QueueingAnalysisMetric.Unavailable(
                    "Arrival-based waiting probability is not determined by rho for non-Poisson arrivals."),
                QueueingAnalysisMetric.Approximate(wqMarchal));
        }

        (QueueingAnalysisMetric baselineP0, QueueingAnalysisMetric baselinePw) = ErlangC(rho, c);
        QueueingAnalysisMetric baselineWqMetric = Derive(baselinePw, value => value * meanS / (c * (1 - rho)));
        if (config.ModelType == QueueingModelType.MGC)
        {
            QueueingAnalysisMetric adjusted = Derive(baselineWqMetric, value => value * (1 + cs2) / 2);
            if (serviceExponential)
            {
                assumptions.Add("Exponential service gives Cs^2=1, so the M/G/C adjustment reduces exactly to M/M/C.");
                return ("Exact M/M/C special case of the M/G/C adjustment", baselineP0,
                    baselinePw, new QueueingAnalysisMetric(adjusted.Value, adjusted.Status, adjusted.Note));
            }
            assumptions.Add("Waiting and queue metrics use an M/M/C baseline adjusted by service variability; baseline P0 and Pw are not M/G/C probabilities.");
            return ("M/M/C baseline with service-variability adjustment", QueueingAnalysisMetric.Unavailable(
                    "Exact M/G/C empty-system probability is not available from this approximation."),
                QueueingAnalysisMetric.Unavailable("The M/M/C baseline waiting probability is not an M/G/C waiting probability."),
                adjusted.Value.HasValue ? QueueingAnalysisMetric.Approximate(adjusted.Value.Value, adjusted.Note) : adjusted);
        }

        QueueingAnalysisMetric ggAdjusted = Derive(baselineWqMetric, value => value * (ca2 + cs2) / 2);
        if (arrivalsPoisson && serviceExponential)
        {
            return ("Exact M/M/C special case of the G/G/C adjustment", baselineP0,
                baselinePw, ggAdjusted);
        }
        assumptions.Add("Waiting and queue metrics use an M/M/C baseline adjusted by arrival and service variability; baseline P0 and Pw are not G/G/C probabilities.");
        return ("M/M/C baseline with arrival- and service-variability adjustment",
            QueueingAnalysisMetric.Unavailable("Exact G/G/C empty-system probability is not available from this approximation."),
            QueueingAnalysisMetric.Unavailable("The M/M/C baseline waiting probability is not a G/G/C waiting probability."),
            ggAdjusted.Value.HasValue ? QueueingAnalysisMetric.Approximate(ggAdjusted.Value.Value, ggAdjusted.Note) : ggAdjusted);
    }

    private static (QueueingAnalysisMetric P0, QueueingAnalysisMetric PWait) ErlangC(double rho, int servers)
    {
        double a = rho * servers;
        double logA = a > 0 ? Math.Log(a) : double.NegativeInfinity;
        double logTerm = 0;
        double logSum = 0;
        for (int n = 1; n < servers; n++)
        {
            logTerm = a > 0 ? logTerm + logA - Math.Log(n) : double.NegativeInfinity;
            logSum = LogAdd(logSum, logTerm);
        }
        double logTermC = a > 0 ? logTerm + logA - Math.Log(servers) : double.NegativeInfinity;
        double logTail = logTermC - Math.Log(1 - rho);
        double logDenominator = LogAdd(logSum, logTail);
        double logP0 = -logDenominator;
        double logPWait = logTail - logDenominator;
        return (ProbabilityFromLog(logP0), ProbabilityFromLog(logPWait));
    }

    private static IReadOnlyList<PriorityClassAnalysisResult> AnalyzePriorityClasses(
        SimulationConfiguration config, double meanA, double meanS, double rho)
    {
        double cumulativeProbability = 0;
        double previousLoad = 0;
        double probabilityTotal = config.PriorityProbabilities.Values.Sum();
        var results = new List<PriorityClassAnalysisResult>();
        foreach ((int priority, double configuredProbability) in config.PriorityProbabilities.OrderBy(p => p.Key))
        {
            double probability = configuredProbability / probabilityTotal;
            cumulativeProbability += probability;
            double load = rho * cumulativeProbability;
            double turnaround = meanS / ((1 - previousLoad) * (1 - load));
            double waiting = turnaround - meanS;
            double classArrivalRate = probability / meanA;
            results.Add(new PriorityClassAnalysisResult(priority, probability,
                SafeMetric(classArrivalRate, AnalysisValueStatus.Exact),
                QueueingAnalysisMetric.Exact(load),
                QueueingAnalysisMetric.Exact(turnaround),
                QueueingAnalysisMetric.Exact(waiting),
                SafeMetric(classArrivalRate * turnaround, AnalysisValueStatus.Exact),
                SafeMetric(classArrivalRate * waiting, AnalysisValueStatus.Exact)));
            previousLoad = load;
        }
        return results.AsReadOnly();
    }

    private static PriorityClassAnalysisResult UnstablePriorityClass(int priority, double probability, double lambda)
    {
        QueueingAnalysisMetric unavailable = QueueingAnalysisMetric.NoFiniteSteadyState("Priority class has no finite steady-state metrics under critical or overloaded total traffic.");
        return new(priority, probability, SafeMetric(probability * lambda, AnalysisValueStatus.Exact), unavailable,
            unavailable, unavailable, unavailable, unavailable);
    }

    private static double SquaredCoefficient(DistributionMoments moments)
    {
        double ratio = Math.Sqrt(moments.Variance) / moments.Mean;
        return ratio * ratio;
    }

    private static QueueingAnalysisMetric Derive(QueueingAnalysisMetric source, Func<double, double> calculation, string? note = null) =>
        source.Value.HasValue
            ? SafeMetric(calculation(source.Value.Value), source.Status, note ?? source.Note)
            : new QueueingAnalysisMetric(null, source.Status, source.Note ?? note);

    private static QueueingAnalysisMetric ProbabilityFromLog(double logProbability)
    {
        if (double.IsNegativeInfinity(logProbability) || logProbability < Math.Log(double.Epsilon))
        {
            return QueueingAnalysisMetric.Unavailable("The probability is positive mathematically but underflows the finite floating-point representation.");
        }
        double probability = Math.Exp(logProbability);
        return SafeMetric(probability, AnalysisValueStatus.Exact);
    }

    private static QueueingAnalysisMetric SafeMetric(double value, AnalysisValueStatus status, string? note = null) =>
        double.IsFinite(value)
            ? new QueueingAnalysisMetric(value, status, note)
            : QueueingAnalysisMetric.Unavailable(note ?? "The derived value is outside the finite floating-point range.");

    private static QueueingAnalysisMetric ApplyMomentClassification(QueueingAnalysisMetric metric, bool approximate) =>
        approximate && metric.Status == AnalysisValueStatus.Exact
            ? metric with { Status = AnalysisValueStatus.Approximate,
                Note = metric.Note ?? "Uses effective positive-truncated Normal moments from the sampler." }
            : metric;

    private static void ValidateMoments(DistributionMoments moments, string parameter)
    {
        if (!double.IsFinite(moments.Mean) || moments.Mean <= 0 || !double.IsFinite(moments.Variance) || moments.Variance < 0)
        {
            throw new ArgumentException($"{parameter} has invalid effective moments.", parameter);
        }
    }

    private static double LogAdd(double x, double y)
    {
        if (double.IsNegativeInfinity(x)) return y;
        if (double.IsNegativeInfinity(y)) return x;
        double maximum = Math.Max(x, y);
        return maximum + Math.Log(Math.Exp(x - maximum) + Math.Exp(y - maximum));
    }
}
