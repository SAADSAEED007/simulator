# Phase 4 — Simulation Results UI/UX Redesign

## Scope and initial audit

The Results page previously put a large summary table above a restricted customer table. The view model read the engine when refreshed and the summary CSV independently read mutable engine data when exported. Results also did not clearly distinguish an empty configuration, a running or paused snapshot, and a user-stopped run.

The engine already exposed a consistent `SimulationStatistics` snapshot through `DiscreteEventSimulationEngine.GetSnapshot()` (`src/QueueSimulator.Engine/Simulation/DiscreteEventSimulationEngine.cs:217`). `StatisticsCollector.BuildStatistics()` creates the customer, server, priority, utilization, queue-area, and system-area metrics (`src/QueueSimulator.Engine/Simulation/StatisticsCollector.cs:177`). The shared `SimulationRunStatus.SyncRoot` already guarded live engine reads and writes.

The redesign keeps the Results page on that existing snapshot and synchronization path. No engine, queueing formula, sampler, scheduling algorithm, termination rule, or Gantt generation code was changed.

## Results page changes

- Replaced the stacked summary with a compact run header, a termination or partial-run status, an observation summary, and four primary observed metrics: mean waiting `Wq`, mean time in system `W`, time-weighted queue length `Lq`, and observed overall utilization.
- Added a tabbed results workspace for Customers, Servers, Priority classes, and Summary. Summary is a dedicated tab, avoiding a duplicate metrics table.
- Made Customers the default tab and gave it the available workspace. It is read-only, virtualized, recycles rows, freezes Customer ID, right-aligns numerical values, and shows em dashes for unavailable fields. The grid retains horizontal scrolling for the additional fields.
- Hid priority-specific customer fields and the Priority classes tab for FCFS. Priority results explain that lower numeric values mean higher priority.
- Kept CSV actions visible in a compact footer. Result exports are unavailable until observations exist; Priority export is additionally unavailable for FCFS.
- Added an empty-state message and navigation actions appropriate to whether a configuration has been prepared.
- Kept time values labeled with the active run’s configured unit.

## Snapshot, configuration, and lifecycle correctness

`ResultsViewModel.Refresh()` (`src/QueueSimulator.Desktop/ViewModels/ResultsViewModel.cs:73`) takes the statistics, active engine configuration, engine state, termination reason, and shared run flags under one `lock (_runStatus.SyncRoot)`. It formats configuration from `engine.Configuration`, so later edits in Simulation Setup cannot mislabel the run. The captured `SimulationStatistics` is retained in `_snapshot`; the Summary CSV exports that same capture rather than rereading the engine.

The page labels completed, paused, running, and stopped snapshots separately, as well as time-horizon, customer-limit, and supplied-event termination. `SimulationRunStatus` and `DashboardViewModel` now publish paused/stopped lifecycle flags for this Results status (`src/QueueSimulator.Desktop/Services/SimulationRunStatus.cs:14`, `src/QueueSimulator.Desktop/ViewModels/DashboardViewModel.cs:156,291`). This adds status reporting only; execution controls and engine semantics are unchanged.

Primary values are unavailable (`—`) until their cohort/time denominator exists; a genuine observed zero remains `0.0000` or `0.00%`. Customer departures, waits, and turnaround remain unavailable for unfinished customers. The two unfinished default-run customers are still represented in the captured customer list.

## Metrics and their existing data sources

All values below come from the existing `StatisticsCollector.BuildStatistics()` calculations. The Results work only formats and describes them.

| Results field | Existing source and cohort |
|---|---|
| Average waiting (`Wq`) | Mean `WaitingTime` over `_completedCustomers`. This is total waiting, including later waits after preemption. |
| Time in system / turnaround (`W`) | Mean `TurnaroundTime` over `_completedCustomers`. |
| Response | Mean `ResponseTime` over `_completedCustomers`; response is first service start minus arrival. Completed customers have started service. |
| Mean service requirement | Mean requested service duration over all admitted customers, including unfinished customers. |
| Mean interarrival | `_interarrivalSum / _interarrivalCount`; only adjacent admitted arrivals contribute, so the first arrival has no interarrival interval. |
| Average queue (`Lq`) | Accumulated queue-length area plus the final interval at the current queue length, divided by observation time. Waiting customers only. |
| Average number in system (`L`) | Accumulated system-count area plus the final interval at the current system population, divided by observation time. Includes queue and service. |
| Per-server utilization | Busy time through the observation end divided by observation time; ongoing service contributes through `currentTime`. |
| Overall utilization | Sum of observed busy server time divided by `server count × observation time`, i.e. configured capacity-time. This is observed utilization, not theoretical traffic intensity `ρ`. |
| Initial waiting probability | Arrival cohort fraction that waited before first service. Later interruption waits are excluded. |
| Any waiting probability | Arrival cohort fraction whose total waiting by observation end is positive, including waits after preemption. |
| All-servers-busy / empty-system fractions | Respective time areas divided by observation time. |

Representative implementation expressions from `StatisticsCollector.BuildStatistics()`:

```csharp
double avgQueueLength = currentTime > 0 ? totalQueueArea / currentTime : 0;
double avgNumberInSystem = currentTime > 0 ? totalSystemArea / currentTime : 0;
double avgWaiting = _completedCustomers.Count > 0
    ? _completedCustomers.Average(c => c.WaitingTime ?? 0)
    : 0;
double avgTurnaround = _completedCustomers.Count > 0
    ? _completedCustomers.Average(c => c.TurnaroundTime ?? 0)
    : 0;
double avgResponse = _completedCustomers.Count > 0
    ? _completedCustomers.Average(c => c.ResponseTime ?? 0)
    : 0;
double avgInterarrival = _interarrivalCount > 0
    ? _interarrivalSum / _interarrivalCount
    : 0;
double overallUtilization = observedCapacityTime > 0
    ? observedBusyTime / observedCapacityTime
    : 0;
```

The UI deliberately distinguishes those engine-level zero defaults from “no data”: it checks the relevant cohort or positive observation duration before displaying them.

## Existing detailed statistics and exports

The Summary tab retains the supported secondary details: waiting and in-service counts, response, service requirement, interarrival, time-weighted system population, throughput, initial and any-waiting probabilities, empty-system and all-servers-busy fractions, busy and idle server time, maximum observed queue, and preemptions. Definitions call out each cohort and denominator. The table scrolls vertically when all rows do not fit.

The Server tab retains server ID, completions, busy time, idle time, utilization, and busy state at observation end. The Priority tab retains admitted, completed, unfinished, mean total waiting, mean response, mean turnaround, and preemption count per class. The customer table retains the existing result fields, including remaining service, priority, and preemption count.

`CsvExportService` (`src/QueueSimulator.Desktop/Services/CsvExportService.cs`) and its CSV schemas were not modified. Customers, servers, priority classes, and summary exports remain available through the same save-dialog path; the view model now ensures the summary export uses the refreshed snapshot.

## Reference scenarios

The final Release executable was run for the default seeded M/M/1 scenario, the manual priority example, and the two-server FCFS example. Values below are observed in Results; the corresponding view-model regression tests also pass.

| Scenario | Observed Results |
|---|---|
| Default stochastic M/M/1, seed 42, horizon 1000 min | 74 admitted, 72 completed, 2 unfinished; `Wq=14.3628`, `W=24.5193`, `Lq=1.0463`, overall utilization `73.14%`. Termination is labeled “Time horizon reached.” |
| Manual preemptive-resume priority | 15 min; 4 admitted and completed; `Wq=2.7500`, `W=6.5000`, mean response `0.2500`, `Lq=0.7333` (`11/15`), utilization `100.00%`. Per priority: waiting `0.5, 3, 7`; turnaround `2, 7, 15`; preemptions `0, 1, 1`. |
| Manual two-server FCFS | 6 min; 4 admitted and completed; `Wq=0.5000`, `W=3.0000`, `Lq=0.3333`, utilization `83.33%`. Each server completed 2; busy time 5 and idle time 1. |
| User-stopped partial run | “Stopped with partial results”; 1 admitted, 0 completed, 1 unfinished. The customer remains `InService`; unavailable waiting, departure, and turnaround values show as dashes. |

## Verification

- SDK: .NET `10.0.404`.
- Release build: **succeeded**, 0 errors, 6 `NU1701` package compatibility warnings (existing OpenTK, OpenTK.GLWpfControl, and SkiaSharp WPF package assets restored from .NET Framework targets). No package or target framework changes were made.
- Full Release test suite: **226 passed, 0 failed, 0 skipped**: 144 Core/Engine and 82 Desktop. The new `ResultsViewModelTests` contain 7 focused cases for empty/ready states, unavailable versus zero values, horizon unfinished results, priority values, seeded reference values, two-server values, and stopped snapshot consistency. Existing lifecycle test coverage was also updated to assert the paused Results label.
- Actual application: launched from the final executable path below. Visually checked the empty state, seeded completed run, unfinished customer rows, Summary tab, two-server table, priority-class table, and stopped partial state. Navigation to Results, Fast speed selection, execution, and customer-grid scrolling were exercised through the running app.
- The application window/client measurement was **1366×768 outer window / 1350×729 client area**. Captures are 1366×768 including the native title bar and frame; no letterboxing was used.
- Export controls and their enabled/disabled state were visually inspected. The CSV save dialog was not manually completed in this pass; exporter schemas and save code remain unchanged, and automated tests passed.
- Alternate display scaling and other physical screen sizes were not manually exercised.

## Screenshots

All images are actual captures of the final executable at 1366×768.

| Evidence | Capture |
|---|---|
| No observations / empty state | [Results-Empty.png](artifacts/phase4/Results-Empty.png) |
| Seeded run, top of customer table and four metrics | [Results-Stochastic.png](artifacts/phase4/Results-Stochastic.png) |
| Final customer rows, including unfinished IDs 73 and 74 | [Results-Unfinished-Customers.png](artifacts/phase4/Results-Unfinished-Customers.png) |
| Detailed Summary tab | [Results-Summary.png](artifacts/phase4/Results-Summary.png) |
| Two-server FCFS results and server table | [Results-TwoServer.png](artifacts/phase4/Results-TwoServer.png) |
| Priority class statistics | [Results-Priority.png](artifacts/phase4/Results-Priority.png) |
| Priority customer table | [Results-Priority-Customers.png](artifacts/phase4/Results-Priority-Customers.png) |
| Stopped run with one unfinished in-service customer | [Results-Stopped-Partial.png](artifacts/phase4/Results-Stopped-Partial.png) |

The customer table has more columns than fit horizontally at this viewport; the horizontal scrollbar remains available and Customer ID stays frozen. The detailed Summary tab can scroll vertically to the remaining metrics.

## Files changed

Application source and tests:

- `src/QueueSimulator.Desktop/Views/ResultsView.xaml`
- `src/QueueSimulator.Desktop/Views/ResultsView.xaml.cs`
- `src/QueueSimulator.Desktop/ViewModels/ResultsViewModel.cs`
- `src/QueueSimulator.Desktop/Services/SimulationRunStatus.cs`
- `src/QueueSimulator.Desktop/ViewModels/DashboardViewModel.cs` (paused/stopped status reporting for Results only)
- `tests/QueueSimulator.Desktop.Tests/ResultsViewModelTests.cs` (new)
- `tests/QueueSimulator.Desktop.Tests/LiveSimulationTests.cs` (paused Results status assertion)
- `artifacts/phase4/` (the eight screenshots linked above)
- `PHASE_4_IMPLEMENTATION_REPORT.md` (this report)

The engine, calculation, sampling, scheduling, termination, visualization/Gantt, CSV export service, Analytics, and other page source files remain unchanged.

## Executable and Git state

- Final executable: `D:\simultor\src\QueueSimulator.Desktop\bin\phase4_final\Release\net10.0-windows\QueueSimulator.Desktop.exe`
- Branch: `ui-ux-redesign`
- Phase 4 remains **uncommitted** and no remote was changed. The working tree contains the Phase 4 source, tests, report, and screenshots for review.

No Phase 5 work was started.
