# Phase 3 — Live Simulation UI/UX and Execution Reliability

## Summary

Phase 3 updates the Live Simulation screen and its view-model lifecycle. The queueing engine, event ordering, simulation algorithms, sampling, formulas, termination rules, and numerical assertions were not changed. A shared synchronization gate now protects UI snapshots and engine event mutations, and a singleton dashboard/run-status service prevents navigation from creating a second dashboard that could start or reset the active engine.

The work remains uncommitted on `ui-ux-redesign`. No remote was contacted and Phase 4 has not started.

## Live dashboard changes

`src/QueueSimulator.Desktop/Views/DashboardView.xaml` now presents:

- Persistent run state and the active configuration summary.
- Clock, termination/progress caption, admitted/completed counts, and state appropriate actions.
- Waiting customers, per-server idle/busy state, and current customer.
- A read-only Future Event List in engine order, bounded to the next 15 events.
- Compact primary metrics and expandable detailed statistics.
- Em dashes when measurements are unavailable, keeping unavailable distinct from an observed zero.

`DashboardViewModel` snapshots engine state, statistics, queue, servers, and ordered events together under the shared gate. Snapshot data is then applied to the UI collections. The average response-time description now identifies the completed-customer cohort used by the existing collector. Progress copy describes admitted/generation progress; it does not imply that admitted customers have completed.

Actions now follow lifecycle state: configure before initialization, run/step when ready, pause/resume/stop while running, step when paused, and reset after an execution has started or ended. Reset asks before discarding results. An execution fault retains the last consistent partial snapshot. Closing during execution requests a stop at the next event and warns that partial results are not persisted.

## Reliability findings and changes

The audited lifecycle issue was that dashboard ViewModels were transient while run/pause/stop flags were instance-local. Navigating during a run could expose a fresh dashboard with a false inactive state. `App.xaml.cs` now registers `DashboardViewModel` as a singleton; `SimulationRunStatus` shares the lock and active/stop state.

The engine is mutated by the asynchronous run loop. Dashboard, Results, Analytics, Cost Analysis, Goodness of Fit, and Setup previously read mutable engine structures without a common synchronization boundary. The run loop now locks around event batches and snapshot reads; the affected readers and setup initialization use the same gate. This is view-model synchronization only; engine algorithms are unchanged.

An XAML parse error during the first runtime launch was traced to literal `\\n` text nodes in the dashboard `UniformGrid`. Those nodes were replaced by actual line breaks. The rebuilt application then opened and rendered the dashboard.

## Verification

Environment: .NET SDK `10.0.404`; target remains .NET 10 WPF.

| Check | Result |
| --- | --- |
| `dotnet build QueueSimulator.slnx --configuration Release` | Succeeded; 0 errors; 15 NU1701 dependency compatibility warnings |
| `dotnet test QueueSimulator.slnx --configuration Release --no-build --no-restore --verbosity normal` | Succeeded; 213 total, 213 passed, 0 failed, 0 skipped |
| Core/engine tests | 144 passed |
| Desktop tests | 69 passed, including 9 new `LiveSimulationTests` |
| `git diff --check` | Passed; no whitespace errors |

Warnings are for OpenTK, OpenTK.GLWpfControl, and SkiaSharp.Views.WPF packages restored against .NET Framework compatibility assets. No source compilation errors occurred.

Focused regression coverage in `tests/QueueSimulator.Desktop.Tests/LiveSimulationTests.cs` verifies:

- Unavailable versus observed-zero metrics and state-dependent actions.
- Queue, server, and FEL snapshots after event stepping.
- Full-speed versus single-event priority result equivalence, including Gantt segments and priority statistics.
- Pause, exactly-one-event stepping, stop with partial results, and reset behavior.
- Shared run status protection against a second dashboard mutating the engine.
- Existing dashboard refresh after setup navigation.
- Horizon termination and two-server live state.

The existing mandatory priority reference tests also pass. They verify the priority dataset’s hand-calculated outputs and scheduling trace. The two-server state is checked by the focused desktop test. The production engine and its calculations remained unchanged.

## Runtime smoke check and screenshots

The newly built executable was launched from:

`D:\simultor\src\QueueSimulator.Desktop\bin\Release\net10.0-windows\QueueSimulator.Desktop.exe`

The main window opened. Setup and Live Simulation were reached, the default seeded M/M/1 setup was prepared, and the run reached the configured 1000-minute horizon. Runtime output showed **74 admitted, 72 completed, 2 unfinished**, matching the expected default run. The completed view retained the waiting customer and busy server as a final observation snapshot and showed no pending events. The FEL ordering and server/queue display were also observed after a one-event step.

Screenshots are in `artifacts/phase3/`:

- [Not prepared](artifacts/phase3/Live-NotPrepared.png)
- [Ready](artifacts/phase3/Live-Ready.png)
- [Running](artifacts/phase3/Live-Running.png)
- [One event stepped](artifacts/phase3/Live-Stepped.png)
- [Completed default stochastic run](artifacts/phase3/Live-Completed-Stochastic.png)

The running capture was taken during the default horizon run (65 admitted, 63 completed at capture); the completed capture shows 74/72 and the two unfinished customers. Screenshots use the available 1366×768 capture surface.

Limitations: I did not obtain a reliable live screenshot of the paused, stopped-partial, completed-priority, or completed-multiserver states. Pause/step/stop lifecycle and priority/multiserver behavior are covered by automated tests, but these specific visual states were not manually captured. The smoke pass confirmed Setup and Live Simulation navigation; Results and Analytics screen rendering was not independently inspected during this run. No separate display-scaling matrix or window-close-during-run manual check was completed. These are verification limits, not test failures.

## Files changed or created

Application files changed:

- `src/QueueSimulator.Desktop/App.xaml.cs`
- `src/QueueSimulator.Desktop/MainWindow.xaml.cs`
- `src/QueueSimulator.Desktop/Services/SimulationRunStatus.cs`
- `src/QueueSimulator.Desktop/ViewModels/AnalyticsViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/CostAnalysisViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/DashboardViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/GoodnessOfFitViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/MainViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/ResultsViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs`
- `src/QueueSimulator.Desktop/Views/DashboardView.xaml`

Tests and deliverables created/changed:

- `tests/QueueSimulator.Desktop.Tests/LiveSimulationTests.cs` (new focused tests)
- `tests/QueueSimulator.Desktop.Tests/SetupViewModelTests.cs` (reset confirmation test construction updated)
- `artifacts/phase3/` (five screenshots listed above)
- `PHASE_3_IMPLEMENTATION_REPORT.md` (this report)

No Core or Engine source files, formulas, simulation algorithms, distribution samplers, or existing numerical test assertions were modified. No commit was created and no changes were pushed.
