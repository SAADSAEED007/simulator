# Viva Preparation

## One-minute overview

QueueSimulator is an educational discrete-event simulator for single- and multi-server queues. Users configure stochastic distributions or a finite manual dataset, scheduling, random seed, and stopping limits. A Future Event List drives arrivals and completions. Results show customer/server observations and compare finite-run measurements with steady-state queueing analysis, explicitly distinguishing exact, approximate, and unavailable values.

## Concepts to explain

**Discrete-event simulation:** the clock jumps to the next scheduled event rather than advancing in fixed increments. Arrivals may begin service or wait; completions free servers and dispatch queued work. A Future Event List orders pending events by time and deterministic tie rules.

**M/G notation:** M denotes memoryless Poisson arrivals or exponential durations; G denotes a general distribution; C is parallel server count. M/G/1 therefore has Poisson arrivals, general service, one server.

**Exponential and discrete Poisson arrivals:** independent exponential gaps create the standard continuous-time Poisson process. The separate discrete option samples a Poisson count per step and converts it to an interval; it is quantized and can be zero. It is a distinct educational sampling model.

**Priority:** smaller priority number is higher. Preemptive-resume interrupts lower-priority service and later continues from remaining work. Equal-priority customers are FIFO. Priority simulation applies more broadly than the exact priority theory, which is limited to stochastic M/M/1.

**Random seed:** a seed initializes the stochastic stream. Repeat a configuration and seed under the same runtime for a reproducible run. Multiple seeds help expose sampling variation; one run does not prove a theoretical result.

**Metric cohorts:** customer wait/response/turnaround averages include completed customers only. Incomplete customers are censored from those averages. Queue length is integrated over time; overall utilization normalizes total busy server-time by total capacity-time. Compare definitions and windows before comparing simulation with theory.

**Exact and approximate theory:** M/M/1, M/M/C Erlang-C, and M/G/1 Pollaczek–Khinchine are exact in supported cases. G/G/1 uses Marchal except exact reductions/special cases. General M/G/C and G/G/C use labeled M/M/C adjustments.

## Suggested demonstrations

1. Run seeded M/M/1 FCFS; show live events, result tables, utilization, and theory comparison.
2. Load the priority-preemption reference and step through interruption/resumption; inspect Gantt and priority results.
3. Configure three-server G/G/C with non-exponential distributions; explain per-server utilization and approximate theory.
4. Configure G/G/1 discrete Poisson arrivals; show a zero gap and same-time event ordering.
5. Import/edit a finite manual list and explain why stochastic steady-state theory is unavailable.

## Common questions

**Why simulate if formulas exist?** Formulas impose restrictive assumptions and usually describe steady state. Simulation can examine finite runs, general input distributions, event-level schedules, priority, and transient behavior.

**Why can measurements differ from theory?** Random variation, initialization, finite duration, horizon censoring, and cohort definitions matter.

**What should you acknowledge?** General multi-server adjustments are approximate; priority theory is limited to M/M/1; discrete Poisson intervals are quantized and may be zero. Those limits are labeled rather than presented as universal exact results.
