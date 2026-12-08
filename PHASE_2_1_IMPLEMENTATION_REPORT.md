# Phase 2.1 — Setup Refinement and Targeted Correctness Verification

**Status:** Implemented and verified; changes remain uncommitted on `ui-ux-redesign`.

## Summary

Refined Simulation Setup feedback, labels, and conditional controls; added safeguards for invalid pending manual-grid edits; and added regression coverage for utilization chart data and the default stochastic M/M/1 theory values. The simulation engine, queueing formulas, scheduling algorithms, samplers, and statistics calculations were not modified.

## Setup changes

- Distribution editors now identify **mean interarrival time** and **mean service time**, and label exponential parameters as arrival rate `λ` or service rate `μ`. Rate units use singular forms such as “per minute”; selected time units are reflected in field descriptions and manual table headers.
- Help text is specific to the selected distribution. Exponential, uniform, normal, gamma, deterministic, and empirical inputs retain their existing model compatibility and validation.
- Random seed is shown in the expanded **Advanced stochastic settings** section. Stochastic-only controls are hidden in manual mode; inactive/automatic termination fields remain disabled. Mode switching retains the separate stochastic and manual inputs, as well as a user's explicit horizon choice.
- The pinned preparation feedback reports current validity. Stochastic mode shows offered load `a = λ/μ`, per-server intensity `ρ = a/C`, and stability state. Manual mode reports row count, validity, and supplied-customer termination context; it does not present stochastic load/stability metrics or stochastic probability guidance.
- The separate manual priority-assignment card was removed. Priority remains conditional on the selected discipline and present in the manual rows where applicable. The existing manual row order and CSV import command/parser remain in use.
- `PrepareSimulation_Click` commits the active DataGrid cell and row, checks WPF validation errors, and blocks initialization when a pending edit is invalid.
- The former always-visible pre-run theory block is a collapsible **Pre-run details** section.

## Utilization chart discrepancy

`AnalyticsViewModel.Refresh()` reads a current engine snapshot. It builds the chart series from `SimulationStatistics.ServerUtilizations`, ordered by server ID, and binds those values directly to the `ColumnSeries<double>` named “Server Utilization.” `StatisticsCollector.BuildStatistics()` computes each server value as that server's busy time divided by the observation horizon, clamped to `[0,1]`; overall capacity utilization is total observed busy capacity divided by server-count times horizon.

The new regression test runs the built-in **Priority preemption reference** through completion and checks horizon `15`, server utilization `1.0`, overall utilization `1.0`, and chart series `[1.0]`. A two-server example checks per-server chart values `[5/6, 5/6]` and overall utilization `5/6`. These results confirm that the chart is bound to actual per-server utilization, rather than the probability all servers are busy or a different statistic.

The reported approximately `0.267` screenshot is inconsistent with the priority example's completed-run value. A fresh chart capture after allowing the chart to settle shows the chart value and tooltip matching the freshly simulated run's measured utilization (`0.731402` for the default seeded stochastic run). The earlier screenshot was captured shortly after navigation; a transient chart entrance animation is a plausible explanation. The view does not explicitly configure an animation duration, so that explanation is not proven. A stale snapshot/refresh timing issue also cannot be excluded from the earlier image alone. The **Refresh** button calls the same snapshot-based `Refresh()` path.

## Default stochastic run and theory

The actual default setup was inspected and run with M/M/1, FCFS, one server, exponential mean interarrival time `10`, exponential mean service time `8`, horizon `1000`, and seed `42`. Setup displayed `λ = 0.1`, `μ = 0.125`, offered load and `ρ = 0.8`, and **Stable**. The run completed at the configured horizon with 74 arrivals and 72 completed customers. Its empirical utilization and customer statistics are sampled run results and are not expected to equal steady-state theory exactly.

The analysis test checks the theoretical values directly: `λ=0.1`, `μ=0.125`, `ρ=0.8`, `P₀=0.2`, `Lq=3.2`, `L=4`, `Wq=32`, and `W=40`. The application showed the completed run in Results and the theoretical comparison in Analytics.

## Manual mode, persistence, and CSV

- Automated tests verify that switching between stochastic and manual modes preserves their independent input data; switching exponential mean/rate entry preserves canonical rate and mean; time-unit conversion preserves physical values; and explicitly selected termination behavior is retained.
- Automated tests verify invalid distribution settings cannot initialize a simulation and corrected inputs clear stale validation feedback. Stochastic priority weights remain accessible and included in the generated configuration.
- The existing `ImportManualCsvCommand` opens the native CSV file dialog and passes file lines to `ParseManualCustomerCsv`. The parser test verifies header-based rows, priorities, and input order. The native dialog itself was not exercised end-to-end in this verification run.
- The code-behind now blocks preparation when the active DataGrid edit fails commit or WPF validation. This path was verified by source inspection; an interactive invalid-cell edit was not reproduced by UI Automation during this run.

## Build and automated tests

Build and tests were run against the isolated Release output path so an already-running executable in the normal output directory was left undisturbed.

- SDK: .NET `10.0.404`.
- Build: `dotnet build QueueSimulator.slnx --configuration Release --no-restore -p:OutputPath=bin/Release/phase2.1/` — succeeded, 0 errors, 6 `NU1701` warnings.
- Warnings concern OpenTK, OpenTK.GLWpfControl, and SkiaSharp.Views.WPF packages restored with .NET Framework assets for the `net10.0-windows` target. They are compatibility warnings, not compilation failures.
- Tests: `dotnet test QueueSimulator.slnx --configuration Release --no-build --no-restore --verbosity normal -p:OutputPath=bin/Release/phase2.1/` — **175 passed, 0 failed, 0 skipped** (144 core/engine tests and 31 desktop tests).
- The suite includes the existing numerical and scheduling assertions, the new utilization chart checks, default theoretical-value checks, mode/input preservation checks, and CSV parser coverage.

## Application smoke check

The isolated Release executable was launched at:

`D:\simultor\src\QueueSimulator.Desktop\bin\Release\phase2.1\QueueSimulator.Desktop.exe`

UI Automation prepared and ran the default stochastic setup, then navigated to Results and Analytics. Results and theory comparison loaded, and the fully settled utilization chart rendered. The manual priority setup screen was also inspected. The additional visible run used this isolated executable; an older process in the standard output directory was not terminated or altered.

### Screenshots

All screenshots are in [`artifacts/phase2.1`](artifacts/phase2.1/).

- [Stochastic setup defaults and current stability feedback](artifacts/phase2.1/Setup-Stochastic.png)
- [Expanded advanced stochastic settings and seed](artifacts/phase2.1/Setup-Advanced.png)
- [Manual priority setup and unit-bearing columns](artifacts/phase2.1/Setup-Manual-Priority.png)
- [Completed stochastic run](artifacts/phase2.1/Live-Stochastic-Completed.png)
- [Stochastic run results](artifacts/phase2.1/Results-Stochastic-Completed.png)
- [Stochastic theory comparison](artifacts/phase2.1/Analytics-Stochastic-Theory.png)
- [Settled utilization chart, including tooltip value](artifacts/phase2.1/Analytics-Utilization-Final.png)

The completed-run screenshot records 74 arrivals/72 completed. Its 73.1402% observed server utilization is distinct from the M/M/1 steady-state reference value of 80%.

## Files changed in the current worktree

The worktree includes the preceding Phase 2 implementation as well as Phase 2.1. Current source and test changes are limited to:

- `src/QueueSimulator.Desktop/App.xaml.cs`
- `src/QueueSimulator.Desktop/Services/SimulationRunStatus.cs` (new)
- `src/QueueSimulator.Desktop/ViewModels/DashboardViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/DistributionEditorViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs`
- `src/QueueSimulator.Desktop/Views/DistributionEditorView.xaml`
- `src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml`
- `src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml.cs`
- `tests/QueueSimulator.Desktop.Tests/SetupViewModelTests.cs`
- `tests/QueueSimulator.Desktop.Tests/AnalyticsUtilizationTests.cs` (new)

The root-level `PHASE_2_IMPLEMENTATION_REPORT.md` and `artifacts/phase2/` are prior Phase 2 deliverables. This phase adds `PHASE_2_1_IMPLEMENTATION_REPORT.md` and `artifacts/phase2.1/` screenshots. No commit was created and nothing was pushed.

## Scope and limitations

No files under Core or Engine were changed in this phase. In particular, formulas, random samplers, simulation termination semantics, scheduling, manual datasets, Gantt data generation, and charting dependencies were preserved. The build and tests provide current verification; visual checks were performed at the captured desktop resolution. Native CSV dialog end-to-end interaction, invalid active-cell interaction, other display scaling, and separate WPF diagnostic trace capture remain unverified.
