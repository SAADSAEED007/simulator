# Technical Documentation

## Architecture

`QueueSimulator.Core` defines configuration, customer/event/statistics models, enums, and interfaces. `QueueSimulator.Engine` implements the discrete-event engine, Future Event List, queue/server scheduling, samplers, statistics, queueing analysis, goodness-of-fit, and related services. `QueueSimulator.Desktop` is the WPF MVVM shell and workflows for Setup, Live Simulation, Results, Analytics, Cost Analysis, and Goodness of Fit. `QueueSimulator.Tests` covers engine/mathematical behavior; `QueueSimulator.Desktop.Tests` covers view models, exports, and UI-facing behavior.

The UI prepares a validated `SimulationConfiguration`; the engine owns event execution and observations. The queueing analysis service is separate from the engine and does not execute a simulation.

## Event execution and scheduling

The Future Event List orders arrivals and service completions by event time and a deterministic sequence. Same-time departures precede arrivals. FCFS selects the earliest waiting customer. Preemptive-resume priority can interrupt a lower-priority job and later resume its remaining service; smaller numeric priority is higher, and equal priorities preserve FIFO order. Service durations must be positive. Discrete Poisson arrival intervals may be zero; the engine retains same-time arrivals and has a one-million-consecutive-zero guard to stop nonprogressing horizon-only runs.

## Randomness

`SeededRandomSource` wraps `System.Random` initialized with the configured integer seed (default 42). Repeating a configuration and seed reproduces the stream under the same implementation/runtime; bit-for-bit output across different .NET runtime versions is not promised. Goodness-of-fit generated samples use an independent seeded stream and do not consume simulation RNG state.

## Models and samplers

Six queue models are supported: M/M/1, M/G/1, G/G/1, M/M/C, M/G/C, G/G/C. Eight concrete distributions: Exponential, Deterministic, Uniform, positive-truncated Normal, Gamma, Erlang, Empirical, and discrete Poisson interarrival. `General` is an enum category, not a sampler. Poisson is offered only as an arrival distribution in G/G/1 and G/G/C. The UI offers FCFS and preemptive priority. A non-preemptive enum exists in Core but is not offered in Setup and analysis rejects it.

## Statistics and theory

`StatisticsCollector.BuildStatistics` computes completed-customer waiting/response/turnaround, all-admitted required-service mean, adjacent-arrival interarrival mean, per-server/overall utilization, time-weighted queue/system population, throughput, arrival-based waiting probabilities, all-server busy fraction, empty-system fraction, priority statistics, preemption counts, busy/idle durations, and Gantt intervals. Horizon-active work is represented as truncated; unfinished customers do not enter completed means. Exact cohorts and formulas are in `MATHEMATICAL_REFERENCE.md`.

Normal sampling rejects and resamples nonpositive values. Theoretical analysis uses a numerical approximation to the positive-truncated Normal moments. General queue formulas and priority applicability are explicitly classified.

## Goodness of fit

The Analytics workflow includes Pearson chi-square and Kolmogorov–Smirnov services. Reference families, grouping/parameter calibration and limits are in the implementation under `src/QueueSimulator.Engine/Analysis`. Discrete or grouped observations require appropriate Pearson categories; classical KS calibration does not apply to every discrete/grouped case. Bootstrap calibration is available only in supported modes. Goodness-of-fit generation uses its own seed and does not alter the simulation stream.

## Build and deployment

Build and test on Windows with .NET 10 SDK:

```powershell
dotnet restore QueueSimulator.slnx
dotnet build QueueSimulator.slnx --configuration Release --no-restore
dotnet test QueueSimulator.slnx --configuration Release --no-build --no-restore --verbosity normal
```

Delivery is a self-contained Windows x64 folder deployment, not a single-file bundle. The executable and runtime/native dependencies are colocated. Normal simulation does not need internet; source restore/build may need the SDK and package access or cache.
