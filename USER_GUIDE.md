# User Guide

## Start a run

1. Open **Simulation Setup** and choose stochastic arrivals or a manual customer dataset.
2. In stochastic mode, select a model, discipline, server count where applicable, time unit, compatible distributions, seed, and stopping condition (customer limit, time horizon, or both).
3. In manual mode, load an example, edit rows, or import CSV columns `CustomerId,ArrivalTime,ServiceDuration,Priority`. IDs must be unique/positive; arrivals finite, nonnegative, and ordered; service durations positive. Manual rows are the complete arrival stream.
4. Select **Prepare simulation**, review validation and summary, then initialize from **Live Simulation**.
5. Use run, pause, resume, step, stop, or reset. Results include customer, server, priority, and summary tables with CSV export. Analytics includes utilization, Gantt, waiting, arrival-gap, turnaround, queue, priority, and theory views.

## Model/distribution compatibility

| Model | Arrival | Service | Servers |
|---|---|---|---|
| M/M/1 | Exponential | Exponential | 1 |
| M/G/1 | Exponential | Supported service distributions | 1 |
| G/G/1 | Supported arrival distributions | Supported service distributions | 1 |
| M/M/C | Exponential | Exponential | 2+ |
| M/G/C | Exponential | Supported service distributions | 2+ |
| G/G/C | Supported arrival distributions | Supported service distributions | 2+ |

The eight concrete distribution types are Exponential, Deterministic, Uniform, positive-truncated Normal, Gamma, Erlang, Empirical, and discrete Poisson interarrival. Poisson is arrival-only in G/G/1 and G/G/C. Exponential interarrival sampling is the standard continuous Poisson arrival-process representation; discrete Poisson samples integer counts times a step and allows zero gaps.

## Distribution parameters

- Exponential: positive mean or positive rate; conversions are reciprocal.
- Deterministic: positive fixed duration.
- Uniform: `0 <= minimum < maximum`.
- Normal: positive mean and standard deviation; nonpositive samples are rejected and resampled.
- Gamma: positive mean and variance; converted to shape `mean^2/variance`, scale `variance/mean`.
- Erlang: positive integer shape and positive phase rate.
- Empirical: positive comma-separated observations, each with equal weight.
- Discrete Poisson: positive lambda (mean count per step, max 700); sample duration is count times step.

Times/rates use seconds, minutes, or hours selected in Setup. Unit conversion preserves physical durations; Poisson lambda remains a count per step while step length is converted.

## Practical configurations

**FCFS:** M/M/1 with Exponential arrival and service, mean gap 10 minutes and mean service 8 minutes, fixed seed, finite horizon/customer limit. An M/G/1 example changes service to Gamma (mean 8, variance 16).

**Priority:** select preemptive priority; smaller numeric priority is higher. Configure class probabilities in stochastic mode or priority per manual row. A higher-priority arrival interrupts a lower-priority job; service resumes from remaining work. Equal priorities are FIFO.

**Multiple servers:** choose M/M/C, M/G/C, or G/G/C with at least two servers. For example, G/G/C with three servers, Uniform arrivals, and Erlang service demonstrates general inputs and per-server utilization.

**Manual:** built-in examples are editable finite datasets. Custom rows can be entered or loaded with the CSV import action. Manual input does not add stochastic customers.

**Discrete Poisson:** choose G/G/1 or G/G/C; arrival distribution Poisson; lambda 1.8 per one-minute step. Zero intervals are valid and appear in Results, Arrival gaps, and CSV. Set a finite stopping condition.

## Interpreting results

Waiting, response, and turnaround means use completed customers. Average service duration uses all admitted customers. Interarrival mean uses adjacent admitted arrivals and excludes the first arrival. Queue/system population averages are time-weighted from time zero. Unfinished customers remain visible but are censored from completed-customer means. Gantt data retains interrupted and resumed service segments. Theoretical values are steady-state results under stated assumptions; read exact/approximate/unavailable labels and finite-run caveats.
