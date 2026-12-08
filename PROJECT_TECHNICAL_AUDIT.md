# QUEUEING SYSTEM SIMULATOR — COMPLETE CODEBASE AUDIT AND TECHNICAL HANDOVER

Audit date: 2026-12-08 (Asia/Karachi)  
Scope: source, project files, tests, XAML, documentation, and repository metadata available under `D:\simultor`.  
Evidence labels: **Source verified** = directly inspected; **Test verified** = historical or executed test evidence; **Independent calculation** = hand calculation/reference; **Inferred** = reasoned from implementation; **Unable to verify** = environment or missing evidence.

## 1. Executive summary

QueueSimulator is a Windows WPF desktop teaching application for finite discrete-event queue simulation plus steady-state queueing analysis, visualization, cost analysis, and goodness-of-fit diagnostics. The implementation is substantially complete in the engine and has unusually strong deterministic tests, including preemptive-resume priority and multi-server cases. The repository is not a Git working tree as presented, and the current machine has no .NET SDK, so current build/test execution and commit metadata could not be verified.

The simulation is a genuine future-event-list DES. It supports six selectable Kendall families—M/M/1, M/G/1, G/G/1, M/M/C, M/G/C, G/G/C—plus a preemptive-resume priority M/M/1 workflow. Stochastic distributions are seeded; manual finite datasets are supported. Theory is exact for M/M/1, M/M/C Erlang-C, and M/G/1 Pollaczek–Khinchine under their assumptions; general multi-server results are explicitly approximate.

Important limitations found: no current test run is possible here; pause/stop use a background task against a mutable engine with no locking; the engine has no public cancellation token; analytical theory does not cover non-preemptive priority; horizon termination truncates active/waiting work rather than draining it; and “completed-customer” metrics deliberately exclude censored customers. These are documented behaviors, not all defects.

## 2. Technology stack

| Area | Finding | Evidence |
|---|---|---|
| Language | C# with nullable reference types and implicit usings | `*.csproj` |
| Framework | .NET 10; Core/Engine/tests `net10.0`; Desktop/tests `net10.0-windows` | project files |
| UI | WPF, executable `WinExe` | `src/QueueSimulator.Desktop/QueueSimulator.Desktop.csproj`, `App.xaml` |
| UI pattern | MVVM using CommunityToolkit.Mvvm source-generated properties/commands | `Desktop/ViewModels/*` |
| Charts | LiveChartsCore.SkiaSharpView.WPF 2.2.0; custom WPF Gantt control | Desktop csproj, `AnalyticsView.xaml`, `GanttChartControl` |
| DI | Microsoft.Extensions.DependencyInjection 11.0.0 | `App.xaml.cs`, Engine DI extensions |
| Math/statistics | In-house formulas; no math package; numerical normal CDF/error function, log-domain Erlang-C, chi-square/KS calculations | `Engine/Analysis/*` |
| Tests | xUnit 2.9.3, Microsoft.NET.Test.Sdk 17.14.1, coverlet collector | both test csproj files |
| Solution | `QueueSimulator.slnx`; 3 production projects and 2 test projects | solution |
| OS | Windows required for WPF; non-UI engine is portable .NET 10 | target frameworks |
| Entry point | WPF `App.OnStartup`, builds DI provider and shows `MainWindow` | `Desktop/App.xaml.cs` |
| Documentation | README, user manual, technical report, mathematical reference, viva guide, phase/final testing reports | `docs/*` |
| Git | `git status` and `git log` fail: “not a git repository” | executed command; branch/commit unavailable |

The historical reports mention six NU1701 compatibility warnings from legacy OpenTK/SkiaSharp graphics dependencies, although those references are transitive/generated rather than explicit in the visible Desktop project file.

## 3. Repository structure

```text
QueueSimulator.slnx
src/
  QueueSimulator.Core/       contracts, enums, events, immutable/result/domain models
  QueueSimulator.Engine/     DES engine, random samplers, statistics, theory, cost, GOF, visualization, DI
  QueueSimulator.Desktop/    WPF views, controls, ViewModels, navigation and CSV exporters
tests/
  QueueSimulator.Tests/      engine/domain/statistics/theory/cost/GOF/visualization tests
  QueueSimulator.Desktop.Tests/ ViewModel and dashboard/export tests
docs/                         user/technical/math/testing/phase documentation and CSV/PNG samples
artifacts/                    generated screenshots and sample UI evidence; excluded from substantive source audit
```

Significant files:

| Responsibility | Locations |
|---|---|
| Contracts | `Core/Abstractions/*.cs` |
| Domain | `Core/Models/Customer.cs`, `Server.cs`, `SimulationConfiguration.cs`, result records |
| Events | `Core/Events/SimulationEvent.cs`, `Core/Enums/SimulationEventType.cs` |
| FEL/queue/servers/clock | `Engine/Simulation/FutureEventList.cs`, `CustomerQueue.cs`, `ServerPool.cs`, `SimulationClock.cs` |
| Engine/statistics | `DiscreteEventSimulationEngine.cs`, `StatisticsCollector.cs` |
| Sampling | `Engine/Random/*.cs` |
| Theory/cost/GOF | `Engine/Analysis/*.cs` |
| Chart data | `Engine/Visualization/SimulationVisualizationDataService.cs` |
| UI | `Desktop/Views/*.xaml`, `Desktop/ViewModels/*.cs`, `Controls/GanttChartControl.*` |
| Exports | `Desktop/Services/*CsvExportService.cs` |

## 4. Architecture and execution flow

```mermaid
flowchart LR
  U[WPF user] --> VM[MVVM ViewModels]
  VM --> CFG[SimulationConfiguration]
  VM --> ENG[ISimulationEngine]
  ENG --> FEL[FutureEventList]
  ENG --> Q[CustomerQueue]
  ENG --> S[ServerPool]
  ENG --> SC[StatisticsCollector]
  ENG --> RNG[Seeded samplers]
  ENG --> SNAP[SimulationStatistics]
  SNAP --> VIZ[VisualizationDataService]
  SNAP --> ANA[QueueingAnalysisService]
  SNAP --> CSV[CSV services]
  VIZ --> CH[LiveCharts/Gantt]
  ANA --> THEORY[Theory comparison / Cost]
```

Startup registers Engine services in `App.xaml.cs`, creates `MainViewModel`, and binds navigation templates in `MainWindow.xaml`. Setup builds and validates a `SimulationConfiguration`; initialization resets clock/FEL/queue/server/statistics state, creates seeded samplers, and schedules initial events. `DashboardViewModel` drives `Step` or batches of `Step` on `Task.Run`; snapshots update bindings. Results and Analytics consume snapshots, trace, visualization data, and theory service. Export services serialize customer, server, priority, summary, cost, chi-square, and KS data.

The separation is good at Core/Engine/Desktop boundaries: Core has no UI dependency; Engine depends on Core; Desktop composes both. The mutable engine is not thread-safe by contract, despite the dashboard calling it from a worker task while UI commands can request pause/stop.

## 5. Discrete-event simulation engine

**Source verified:** `Engine/Simulation/DiscreteEventSimulationEngine.cs`, `FutureEventList.cs`, `SimulationEvent.cs`.

- The clock is a monotonic `double`, reset to zero and advanced directly to the next event timestamp; there are no fixed time steps.
- The FEL is `SortedSet<SimulationEvent>`, ordered by time, event type precedence, then sequence number. `SimulationEvent` precedence is Departure, SimulationEnd, Arrival. Duplicate sequence numbers are rejected by the FEL.
- Event types are Arrival, Departure, and SimulationEnd.
- Arrival samples service, records the arrival, starts service on the first idle server, otherwise enqueues; preemptive priority may interrupt a preemptable server.
- Departure validates server, customer, and exact expected completion timestamp. Mismatched/stale departures are ignored and traced.
- Equal-time departures run before arrivals, so a server released at time `t` can accept an arrival at `t`; the horizon marker runs before arrivals at that timestamp.
- Zero-duration service/interarrival values are rejected by configuration/samplers or by the engine’s “must advance time” guards. Initial arrival at zero is an explicit option.
- Preemption removes the matching old departure from the FEL, preserves remaining service, records a segment, enqueues the interrupted customer, and starts the incoming customer.
- Idle server selection is lowest-ID first (`FirstOrDefault` over the server list). Preemption chooses the eligible busy server by pool implementation; equal priorities do not preempt.
- Execution is synchronous in the engine. Dashboard batching is asynchronous at the UI layer; no lock or cancellation token is present.
- Determinism is expected for equal configuration/seed because `SeededRandomSource` wraps `System.Random(seed)` and event ordering is explicit. Sampling streams are shared by arrival/service/priority draws in normal simulation; policy changes can alter when/which random draws occur.

Pseudocode faithful to the source:

```text
Initialize(config): validate; reset all components; create seeded source/samplers
  manual mode: schedule supplied arrivals (subject to horizon/count)
  stochastic mode: schedule horizon marker if present; schedule initial/next arrival
Step(): dequeue minimum event; advance clock
  Arrival: create customer; record; assign idle server, else preempt eligible server or enqueue
           if stochastic and count/horizon allow, schedule next arrival
  Departure: ignore if server/customer/timestamp no longer match
             otherwise release and complete; before horizon, dispatch next queued customer
  End: finalize observation; clear FEL; complete with horizon reason
  record trace; complete if FEL empty
```

Worked deterministic trace (manual, one server, FCFS): customer A arrives 0/service 3 → starts; B arrives 1/service 2 → waits; A departs 3 → B starts; B departs 5 → completed. Queue area is 2 customer-time units over [0,5], average queue 0.4; A waits 0, B waits 2; utilization is 1.0. At a departure/arrival tie the departure is processed first.

## 6. Queueing models and Kendall notation

| Model | UI selectable | Validation | Theory |
|---|---:|---|---|
| M/M/1 | Yes | exponential arrivals/services; exactly 1 server | exact birth-death |
| M/G/1 | Yes | exponential arrivals; concrete service distribution; 1 server | exact P–K |
| G/G/1 | Yes | supported concrete arrival/service; 1 server | variability approximation |
| M/M/C | Yes | exponential arrivals/services; C servers | exact Erlang-C |
| M/G/C | Yes | exponential arrivals; concrete service; C servers | approximate variability adjustment |
| G/G/C | Yes | concrete arrival/service; C servers | approximate variability adjustment |
| Preemptive priority M/M/1 | discipline option, stochastic restriction | M/M/1, explicit priority probabilities, 1 server | priority formulas |

`QueueingModelType` and `SimulationConfiguration.ValidateModelDistributionCompatibility` implement the matrix. There is no M/D enum; deterministic service is a distribution usable in G/G/1 or G/G/C, not a separately named model. The queue is lossless/unbounded: no rejection or finite capacity is implemented. Calling population is effectively infinite. Non-preemptive priority is simulatable but rejected by analytical theory. Manual priority data is simulatable but has no stochastic priority theory.

## 7. Probability distributions and random generation

Implemented samplers (`Engine/Random`):

| Distribution | Parameters/formula | Moments/notes |
|---|---|---|
| Exponential | `-ln(1-U)/rate` | mean `1/rate`, variance `1/rate²`; parameter is rate, not mean |
| Deterministic | constant `mean` | variance 0 |
| Uniform | `min + U(max-min)` | mean `(min+max)/2`, variance `(max-min)²/12` |
| Normal | Box–Muller-style normal, resampling/rejection for positive values | configured mean/sd; effective positive-truncated moments are computed and theory labels them approximate |
| Gamma | Marsaglia–Tsang family algorithm | shape/scale or mean/variance conversion; mean `kθ`, variance `kθ²` |
| Erlang | sum of `shape` exponential samples | mean `shape/rate`, variance `shape/rate²` |
| Empirical | sampled observation from supplied positive observations | empirical mean/variance |

`DistributionConfiguration.Validate` rejects nonfinite/invalid parameters, negative or zero values where incompatible, invalid ranges, and empty empirical observations. Poisson is not a simulation sampler; it appears in the GOF module as a discrete count reference. Poisson arrivals in the DES are represented by exponential interarrival durations, not a sampled count per step.

`SeededRandomSource` uses `System.Random`. The engine creates one shared source and separate sampler objects for arrival and service. GOF independent sampling uses its own seeded stream. First stochastic arrival is either exactly zero (`FirstArrivalAtTimeZero`) or one sampled interarrival. Time-unit conversion is performed in `SimulationSetupViewModel` by preserving physical rates/durations; tests cover exponential and duration conversion. No independent arrival/service random streams are exposed, so changing a scheduling path can change later shared draws.

## 8. Scheduling disciplines

`SchedulingDiscipline` exposes FCFS, non-preemptive priority, and preemptive priority. No LCFS, SJF, SRTF, Round Robin, or random discipline is implemented.

- FCFS uses `Queue<Customer>` and arrival order.
- Both priority modes use `SortedSet<QueueEntry>` ordered by lower numeric priority first, then stable arrival sequence, then enqueue sequence. Thus priority 1 outranks priority 2; equal priority is FIFO.
- Non-preemptive priority only affects queued-customer choice after a departure.
- Preemptive priority checks an incoming customer against a preemptable server; it interrupts only lower-priority work, preserves remaining time, and resumes later. It is restricted to one server in configuration for stochastic priority theory, though the engine’s server abstraction is multi-server.
- `Customer` accumulates waiting across initial queueing and post-preemption waiting. Response time is first service start minus arrival; turnaround is completion minus arrival.
- Gantt segments are split at preemption/resumption; interrupted service is not restarted.
- Aging/starvation prevention is absent. A continuous stream of higher-priority work can starve lower priorities.

The tests explicitly cover equal-priority FIFO, nested preemption, repeated preemption, stale departure rejection, and horizon truncation. Textbook behavior is not assumed where theory is intentionally unavailable.

## 9. Configuration and termination

Configuration fields include model, server count, discipline, time-unit label, arrival/service `DistributionConfiguration`, seed, optional `MaxSimulationTime`, optional `MaxCustomers`, `FirstArrivalAtTimeZero`, optional `ManualCustomerDataset`, and priority probabilities.

Validation requires a positive server count; one-server model restrictions; valid distributions; positive finite horizon/count when supplied; valid priority probabilities; and at least one termination criterion unless validation is explicitly being performed for analysis. Manual customers are validated separately. Simulation does not support a warm-up period, independent replications as a product mode, finite queue capacity, rejected arrivals, or a drain-after-horizon mode.

Stochastic horizon: a `SimulationEnd` event is scheduled; arrivals at or after the horizon are not scheduled; departures at the exact horizon precede the end marker; active service and waiting customers are truncated and remain incomplete. Manual horizon mode filters arrivals with `ArrivalTime < horizon`, then also schedules the end marker. Max-customer mode stops scheduling new arrivals at the count, but the FEL drains already admitted customers. With no horizon, the final event-list exhaustion completes the run. A manual dataset itself is a termination source. `Step` completion reasons distinguish horizon, maximum customers, and exhausted FEL.

## 10. Customer and server models

`Customer` stores immutable ID, arrival time, original service duration, priority, stable arrival sequence; mutable interarrival, remaining service, status, first service start, last resume, completion, preemption count, assigned server, accumulated waiting, and waiting-since. Waiting is exposed only after completion; `GetWaitingTimeAt` supports partial snapshots. Remaining service is computed at a snapshot for active service. Invalid IDs/times/service values are rejected.

`Server` stores ID, `Idle/Busy` state, current customer, current service start, and accumulated busy time. `AssignCustomer` requires idle state; `ReleaseCustomer` adds elapsed busy time and returns the customer. `ServerResult` includes completions, busy/idle time, utilization, segments, and active state.

`SimulationStatistics` contains arrivals/completions/preemptions, horizon, completed-customer averages, admitted service/interarrival averages, time-weighted queue/system lengths, maximum queue, busy/idle time, utilization, busy-server/empty/all-busy fractions, waiting probabilities, throughput, server/customer/priority results, and Gantt segments.

## 11. Mathematical formula inventory and assessment

### Customer and observed metrics

| Metric | Implemented expression/algorithm | Cohort/units |
|---|---|---|
| Interarrival | current arrival minus previous arrival; first is null | admitted arrivals, time |
| Waiting | accumulated waiting plus waiting-since intervals; completed property | completed customers for averages |
| Response | first service start − arrival | customers that started/completed in average |
| Turnaround/time in system | completion − arrival | completed customers |
| Remaining service | original remaining minus elapsed active segment | active/unfinished snapshot |
| Queue length | event-change area `Σ oldLength·Δt / horizon` | time-weighted |
| System population | arrival/departure area `Σ population·Δt / horizon` | time-weighted |
| Throughput | completed count / observation time | customers/time |
| Utilization | busy time / `serverCount·observation time` | capacity-time |
| Empty/all-busy | reconstructed interval area / observation time | time fraction |
| Initial/any waiting | waiting sets or `GetWaitingTimeAt` counts / total arrivals | admitted-arrival fraction |

These are in `StatisticsCollector.BuildStatistics`, `Customer`, and `Server`. Zero-time denominators return 0 for observed metrics; unfinished customers have null completion/wait/turnaround/response and are excluded from those averages. Final active intervals are included in snapshot/Gantt calculations. Horizon truncation creates censoring bias by design.

### Theory formulas

`QueueingAnalysisService` computes means and moments from sampler `Moments`, then:

- `λ = 1 / E[A]`; `μ = 1 / E[S]`; offered busy load `a = E[S]/E[A] = λE[S]`; `ρ = a/C`.
- Stability: stable if `a<C`, critical if equal, overloaded if greater. Critical/overloaded stationary delay/length metrics are explicitly unavailable.
- M/M/1: `P0=1−ρ`, `Pwait=ρ`, `Wq=E[S]ρ/(1−ρ)`, `W=Wq+E[S]`, `Lq=λWq`, `L=λW`.
- M/M/C: Erlang-C uses `a=λ/μ`, `P0=[Σ(n=0..C−1)a^n/n! + a^C/(C!(1−ρ))]⁻¹`; probability of wait is the Erlang-C tail; `Wq=Pwait·E[S]/(C(1−ρ))`; log-domain arithmetic is used for large C.
- M/G/1: Pollaczek–Khinchine, `Wq=λE[S²]/(2(1−ρ))`, with `E[S²]=Var(S)+E[S]²`.
- General single-server: variability approximation using `Ca²=Var(A)/E[A]²`, `Cs²=Var(S)/E[S]²`.
- General multi-server: M/M/C waiting result adjusted by effective variability; output is marked approximate.
- Little’s Law is used as `L=λW`/`Lq=λWq` in analysis, not as a universal claim about censored finite-run observations.
- Priority class formulas calculate cumulative class load and class W/Wq; aggregate priority theory is restricted to preemptive-resume M/M/1.

The M/M/1 reference λ=.8, μ=1 gives ρ=.8, P0=.2, L=4, Lq=3.2, W=5, Wq=4 by independent calculation and matches the documented formula path. This is theory, not a finite-run guarantee.

Potential semantic caution: `AverageWaitingTime` is completed-customer total waiting; `ProbabilityAnArrivalWaited` is initial waiting only. The UI and theory comparison describe this distinction, but users can still compare unlike quantities if they ignore definitions. Overall utilization uses full configured capacity-time, as required. The `GetAllBusyArea` reconstruction is exact for non-overlapping per-server segments assuming valid segment history; static inspection did not identify a confirmed defect.

## 12. Dashboard and controls

States are `NotStarted`, `Initialized`, `Running`, `Paused`, and `Completed`; the dashboard also displays a ViewModel-only “Stopped (partial results)” label. Commands are Run-to-completion, Pause, Resume, Stop, Reset, and Step. Upcoming FEL events (first 15), clock, queue/busy counts, progress, counters, averages, probabilities, throughput, and utilization are bound.

Run processes batches of 500 events on `Task.Run`; pause is a volatile flag polled between batches; stop likewise finishes no more than the current batch and retains a snapshot. Reset reinitializes the same configuration. Step processes one event synchronously. Progress uses horizon ratio, customer-count ratio, or completion state. There is no engine-level pause/resume state; pause belongs to the ViewModel. The main risk is concurrent mutable access if a command or refresh overlaps engine mutation; no synchronization is visible.

## 13. Results and CSV

`ResultsViewModel` exposes summary, customer, server, and priority results and delegates to `CsvExportService`. Exported datasets include:

- customers: ID, arrival/interarrival, required and remaining service, first start, completion, waiting, turnaround, response, server, status, priority, preemption count;
- servers: server ID, completions, busy/idle time, utilization, active flag;
- priorities: priority, admitted/completed/incomplete, average waiting/response/turnaround, preemptions;
- summary: arrivals/completions/time, averages, queue/system areas, throughput, utilization, waiting probabilities, empty/all-busy fractions.

CSV values use invariant culture, UTF-8 BOM, quoted text, and empty cells for nulls. Incomplete customer values remain empty where the model returns null. Display/export are snapshot-based and do not independently recompute metrics.

## 14. Analytics and graphs

`AnalyticsView`/`AnalyticsViewModel` provide server utilization (column), Gantt timeline (custom control), waiting and turnaround (scatter), arrival gaps (scatter), queue length (step line), priority waiting/turnaround (columns), and theory comparison. Queue length is explicitly built from event intervals and rendered as a `StepLineSeries`, not a generic interpolated line. Axes are labeled with configured time units; empty datasets produce empty series. Large-dataset performance is not benchmarked in the repository.

`SimulationVisualizationDataService` transforms customer results, trace/queue changes, Gantt segments, and priority statistics. Priority graphs are marked applicable only to priority simulations. Static inspection and tests support genuine data sources, including ties, parallel server lanes, idle/unused servers, truncation, and reset clearing. Visual correctness beyond source/tests is historical documentation only; no current UI could be launched here.

## 15. Gantt chart

Service execution history is stored as `GanttSegment` records by `StatisticsCollector`, not reconstructed solely from final customer rows. Start/preemption closes a segment; resume opens another; completion closes the final segment; horizon snapshots add truncated active segments. The custom `GanttChartControl` maps segments to independent server lanes with time-proportional rectangles, customer labels/colors, tooltips, and idle spans. Parallel servers retain separate lanes. Waiting periods are not drawn as service rectangles; they are visible indirectly in customer/queue charts. Unfinished waiting customers have no service segment.

Representative expected timeline for one server: `S1: [0,3] C1 | idle [3,4] | [4,6] C2`. For preemption: `S1: [0,2] C1(preempted) | [2,4] C2 | [4,7] C1(resumed)`. Tests cover multi-server, idle, simultaneous departures, priority, preemption, and horizon truncation.

## 16. Cost Analysis

`QueueingCostAnalysisService` is functional. It supports steady-state server-count optimization, named alternatives, and finite-run observed cost. Inputs include server operating cost/time, queue-waiting cost/customer-time, time-in-system cost/customer-time, currency/time-unit labels, cost mode, base stochastic configuration, candidate server counts, and observed statistics.

Steady-state: operating rate `C·serverRate`; customer delay rate is `Lq·queueCost` or `L·systemCost`; total rate is their sum. Critical/overloaded/unavailable theory candidates are ineligible. Optimization is a bounded search over supplied counts, not a global optimum. Manual datasets are rejected for steady-state optimization. Observed cost uses queue/system areas (`average·horizon`), `C·operatingRate·horizon`, selected customer-area cost, and total accumulated cost; average rate is total/horizon when horizon > 0. Unit labels must match. Dimensional checks are sound from static inspection; no independent runtime verification was possible.

## 17. Goodness of Fit

The module is functional, with Pearson chi-square and continuous one-sample KS.

- Chi-square supports categorical, Poisson, and continuous reference workflows; expected bins are pooled where required; zero expected probability is handled explicitly; fitted parameters do not receive unsupported p-values/degrees of freedom; grouped-data fitting is reported unavailable.
- KS accepts raw continuous observations only. It computes sorted empirical/theoretical CDFs, `D+`, `D−`, and `D=max(D+,D−)`, rejects discrete/grouped references as classically inapplicable, retains ties, and reports decision/p-value/calibration warnings.
- Fixed continuous references use exact finite-sample calibration through n=200 and asymptotic/Stephens correction above that threshold according to the implementation/documentation.
- Supported estimated-family inference uses refitted parametric bootstrap; reported Monte Carlo standard error is `sqrt(p(1-p)/(B+1))` and p-value uses `(1+exceedances)/(B+1)`.
- Inputs, sample sizes, nonfinite values, significance levels, bins, and cancellation are validated.

The UI, detailed result tables, charts, and CSV exporters are implemented. The statistical distinction “fail to reject is not proof” is documented. Current execution is unverified; historical tests cover fixed references, fitted bootstrap, invalid inputs, ties, cancellation, and export.

## 18. Manual datasets and CSV

`ManualCustomerDataset`/`ManualCustomerRecord` support built-in examples, editable rows, deletion, and setup ViewModel validation. Required data are positive unique IDs, nonnegative arrival times in nondecreasing order, positive finite service duration, and priority as applicable. Interarrival values are calculated from arrival timestamps; tied arrivals are retained in stable input order with zero gaps. Manual mode bypasses stochastic service/arrival sampling and uses supplied service durations. The inspected built-in options include ordinary FCFS, simultaneous-arrival/multi-server cases, priority/preemption cases, and course-style examples; exact names/descriptions are defined in `SimulationSetupViewModel` and should be treated as the authoritative list.

The visible simulation setup is not a general CSV importer for customer datasets: CSV services primarily export results. No standalone manual-customer CSV import path was found in the inspected source. This is a feature gap relative to the requested audit topic and should not be inferred from export functionality.

## 19. Time units and conversion

The UI offers named units with seconds-per-unit conversion in `TimeUnitOption`. Setup conversion preserves physical meaning: durations are multiplied by old/new unit factors and rates are converted inversely. Configuration stores a label and numerical values in the selected simulation unit; graphs/CSV use the label. Cost analysis requires matching labels but does not itself convert costs. Manual records are interpreted in the currently selected units. A comprehensive dimensional audit of every distribution parameter/cost path was not executable, but the dedicated setup test verifies exponential and duration-preserving changes.

## 20. Automated testing and validation

Test projects/classes found:

- Core/engine: models, deterministic DES scenarios, event ordering, engine components, distributions, single/multi-server stochastic and deterministic models, preemptive priority, queueing analysis, cost analysis, visualization, chi-square, KS.
- Desktop: setup, distribution/export, dashboard controls, cost analysis ViewModel, goodness-of-fit ViewModel/export.

The visible test inventory covers engine transitions, equal timestamps, stale departures, seed reproducibility, all six model validations, samplers and moments, manual data, multi-server dispatch, preemption, theory references, stability, cost modes, chart data, chi-square, KS exact/bootstrap/cancellation, CSVs, ViewModels, pause/resume/stop/reset.

Command attempted: `dotnet test QueueSimulator.slnx --no-restore --verbosity normal`. Result: **unable to run**; no .NET SDK was installed/available (`No .NET SDKs were found`). No current pass/fail count is claimed. `docs/Phase13-Completion-Report.md` and `docs/Final-Testing-Report.md` report a historical Release run of **159 passed, 0 failed, 0 skipped** (144 core, 15 desktop), plus historical WPF smoke testing; this was not reproduced in this environment.

Coverage percentages were not measured. UI bindings, cancellation/race behavior, CSV manual import, large-data performance, and all cross-unit cost paths remain partially or unknown from automated evidence.

## 21. Independent verification

Performed by source/reference reasoning, not by executing the application:

1. M/M/1 λ=.8, μ=1 → ρ=.8, P0=.2, Lq=3.2, L=4, Wq=4, W=5; matches the implemented formula expressions.
2. Single-server FCFS trace A(0,3), B(1,2) → departures at 3 and 5, queue area 2, average queue .4, utilization 1.0; matches engine event logic.
3. Departure precedence at equal timestamp is explicit in `SimulationEvent.TypePrecedence` and covered by named tests.
4. Horizon event precedes arrivals at the same horizon and truncates active service; explicit engine code and tests support this.
5. Preemption preserves remaining service by subtracting elapsed active time; explicit `Customer.Preempt`/engine path and tests support this.
6. Critical/overloaded analytical states return unavailable finite steady-state delay metrics.

Large datasets, actual random sequences, UI rendering, and current numerical outputs are **Unable to verify** because the .NET SDK/runtime was unavailable.

## 22. Feature inventory

| Feature | Status | UI | Math verification | Tests | Key references | Limitation |
|---|---|---|---|---|---|---|
| FEL DES | Implemented | Dashboard | Source + historical tests | Yes | Engine simulation | mutable, no lock |
| Six Kendall modes | Implemented | Setup | Source + historical tests | Yes | `SimulationConfiguration` | exact theory varies |
| Manual finite data | Implemented | Setup | Source + tests | Yes | Manual models/setup VM | no customer CSV import found |
| Seeded stochastic sampling | Implemented | Setup | Source + tests | Yes | Random/*.cs | shared stream |
| FCFS/priority | Implemented | Setup | Source + tests | Yes | `CustomerQueue` | no aging |
| Preemptive resume | Implemented, restricted | Setup | Source + tests | Yes | Engine/Customer | one-server stochastic theory |
| Observed statistics | Implemented | Dashboard/Results | Source + tests | Yes | `StatisticsCollector` | censored horizon cohort |
| Theory comparison | Implemented | Analytics | Source + historical tests | Yes | `QueueingAnalysisService` | no non-preemptive theory |
| Graphs/Gantt | Implemented | Analytics | Source + tests | Yes | visualization/custom control | UI run unavailable here |
| CSV export | Implemented | Results/analysis | Source + tests | Yes | Desktop Services | no import path found |
| Cost analysis | Implemented | Cost Analysis | Source + tests | Yes | `QueueingCostAnalysisService` | bounded optimization |
| Pearson chi-square | Implemented | GOF | Source + historical tests | Yes | `GoodnessOfFitService` | fitted calibration limitations |
| KS | Implemented | GOF | Source + historical tests | Yes | `KolmogorovSmirnovTestService` | continuous raw data only |
| Pause/stop | Partially implemented | Dashboard | Source only current | Historical desktop test | `DashboardViewModel` | no engine synchronization/token |
| UI live rendering | Unverified current | WPF | Historical smoke report | Historical | Desktop | SDK unavailable |
| Git provenance | Unable to verify | N/A | N/A | N/A | repository metadata | no `.git` detected |

## 23. Bugs, risks, and weaknesses

| ID | Severity | Finding/evidence | Impact/confidence |
|---|---|---|---|
| R-01 | High | Current environment cannot build/test; no SDK. | Release state cannot be independently certified here. Reproduced environment check. |
| R-02 | High | Dashboard uses `Task.Run` over mutable engine; pause/stop flags are volatile but engine collections/statistics have no locking. | Potential race if refresh/command overlaps event mutation; static inspection, not reproduced. |
| R-03 | Medium | No public cancellation token; stop is cooperative and batch-bound. | Stop can process up to 500 events before visible stop; source verified. |
| R-04 | Medium | Horizon truncates rather than drains. | Completed-customer metrics are censored and can differ materially from an intuitive “finish the run” expectation; documented/source verified. |
| R-05 | Medium | Theory comparison pairs initial waiting probability with theory and separately warns that post-preemption waiting is not comparable. | Misinterpretation risk for priority runs; documented/source verified. |
| R-06 | Medium | Non-preemptive priority is simulatable but analytical service throws `NotSupportedException`. | UI must not present theory as available for that discipline; source verified. |
| R-07 | Medium | No customer CSV import was found, although export is implemented. | Manual reproduction from external CSV requires UI row entry or code; source inspection. |
| R-08 | Low | Shared RNG stream means policy/path changes alter later random draws. | Reproducibility is configuration/seed-specific, not stream-independent; source verified. |
| R-09 | Low | No aging or finite queue capacity. | Starvation/unbounded queue are valid model limitations but need prominent explanation; source verified. |
| R-10 | Low | Historical reports mention six graphics compatibility warnings. | Build hygiene/packaging risk; historical documentation, current build unverified. |

No confirmed mathematical error was established by static inspection; the tests and documented formulas are internally coherent. Items above marked “risk” are not claims that a runtime failure was reproduced.

## 24. Current development state

Mature: Core contracts/models, FEL engine, queue/server handling, deterministic and seeded simulation, statistics, Gantt/visualization data, six-model validation, cost analysis, chi-square, KS, and broad unit tests. Less mature or conditionally exposed: non-preemptive-priority theory, fitted/grouped GOF calibration, UI concurrency/cancellation, current packaging verification, confidence intervals/replication analysis, and manual customer CSV import.

The documentation describes Phase 13 as complete and reports live WPF smoke tests, but those claims are historical evidence only in this audit. No overall percentage is assigned because no externally defined requirements baseline was supplied.

## 25. Recommended next steps (not implemented)

1. Install/pin the .NET 10 SDK and rerun build/test in Release, recording exact SDK and warning output.
2. Add engine synchronization or confine all engine mutation/snapshot reads to one serialized execution context; add cancellation tokens.
3. Add explicit tests for concurrent dashboard interaction, stop latency, and repeated pause/resume.
4. Decide/document whether horizon runs should drain, truncate, or offer both modes.
5. Add a validated manual-customer CSV import if reproducible external datasets are required.
6. Add replication/warm-up/confidence-interval support if the project is used for research-quality stochastic inference.
7. Make unavailable theory states and censored cohorts prominent in every relevant UI/export.
8. Preserve the historical reports but refresh them after a reproducible current build.

## 26. Important files and source-code locations

See the directory table in section 3. The highest-value handover files are:

- `src/QueueSimulator.Engine/Simulation/DiscreteEventSimulationEngine.cs`
- `src/QueueSimulator.Engine/Simulation/StatisticsCollector.cs`
- `src/QueueSimulator.Core/Models/SimulationConfiguration.cs`
- `src/QueueSimulator.Core/Models/Customer.cs`
- `src/QueueSimulator.Core/Events/SimulationEvent.cs`
- `src/QueueSimulator.Engine/Analysis/QueueingAnalysisService.cs`
- `src/QueueSimulator.Engine/Analysis/QueueingCostAnalysisService.cs`
- `src/QueueSimulator.Engine/Analysis/GoodnessOfFitService.cs`
- `src/QueueSimulator.Engine/Analysis/KolmogorovSmirnovTestService.cs`
- `src/QueueSimulator.Engine/Visualization/SimulationVisualizationDataService.cs`
- `src/QueueSimulator.Desktop/ViewModels/DashboardViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/AnalyticsViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs`
- `src/QueueSimulator.Desktop/Controls/GanttChartControl.xaml.cs`
- `tests/QueueSimulator.Tests/DeterministicEngineScenariosTests.cs`
- `tests/QueueSimulator.Tests/PreemptivePriorityTests.cs`
- `tests/QueueSimulator.Tests/QueueingAnalysisTests.cs`
- `docs/Final-Testing-Report.md` and `docs/Phase13-Completion-Report.md` (historical evidence)

## AI-to-AI handover summary

This is a .NET 10 WPF MVVM queue simulator split into Core, Engine, Desktop, and xUnit tests. The Engine runs a seeded, deterministic FEL DES with explicit departure/end/arrival ordering, single or shared multi-server pools, FCFS and priority queues, and preemptive-resume priority with stale departure invalidation and remaining-service accounting. It supports M/M/1, M/G/1, G/G/1, M/M/C, M/G/C, and G/G/C configurations; exact M/M/1, M/M/C, and M/G/1 theory plus labeled general approximations. Statistics use event-area time weighting, completed-customer cohorts for delay averages, and capacity-time utilization. Analytics contain real queue step data, Gantt service segments, server/customer/priority graphs, and theory comparison. Cost, Pearson chi-square, KS, exports, and broad tests are implemented. The present audit could not run .NET because no SDK is installed; historical documentation reports 159 passing tests and WPF smoke verification. Key unresolved risks are UI/engine concurrency, cooperative stop behavior, horizon censoring semantics, absent customer CSV import, restricted analytical theory, and unverified current build provenance.

## Audit mutation record

No application source files were modified. One new file was created: `PROJECT_TECHNICAL_AUDIT.md`. No files were deleted or overwritten.
