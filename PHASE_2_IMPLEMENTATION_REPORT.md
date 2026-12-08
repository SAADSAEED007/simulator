# Phase 2 — Simulation Setup UI/UX and Workflow Redesign

## Status

Phase 2 is implemented on branch `ui-ux-redesign`. The Phase 1 checkpoint is preserved at `0dc7be653d4db97ea07022ec6af73dd4704bf10f` (`Complete Phase 1: application shell and shared UI design system`). Phase 2 changes remain uncommitted and have not been pushed.

## Setup workflow changes

- [SimulationSetupView.xaml](src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml) now presents explicit **Stochastic arrivals** and **Manual customer dataset** modes. Distribution editors are visible in stochastic mode; the ordered customer table, examples, add/remove controls, and CSV import are visible in manual mode.
- Model, scheduling, server count, seed, and time unit remain shared configuration. Scheduling choices have user-facing labels. Single-server models force one server and disable the count field; multi-server models retain an editable count.
- The primary **Prepare simulation** action stays pinned at the bottom. Before it invokes the VM command, [SimulationSetupView.xaml.cs](src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml.cs) commits pending DataGrid cell and row edits. A successful prepare initializes the existing engine and navigates to Live Simulation.
- Entering manual mode disables the default horizon automatically; a horizon the user has explicitly changed is retained. Manual mode identifies that only the supplied rows are generated and that a finite manual run has no stochastic steady-state load or stability interpretation.
- The first-arrival-at-zero option is in Advanced stochastic settings. Existing time-unit conversion remains in place for distributions, horizons, and manual row times.
- The existing example data and CSV parser were preserved. The priority column is shown only for priority scheduling; the manual screenshot confirms the four priority example rows and values.

## Defaults and formulas shown in Setup

The startup configuration is M/M/1, FCFS, one server, minutes, seed 42, arrival exponential mean 10 (canonical rate `λ = 0.1` per minute), service exponential mean 8 (canonical rate `μ = 0.125` per minute), and a 1000-minute horizon. The first stochastic arrival remains at time zero and is now exposed under Advanced settings.

The exponential parameter UI in [DistributionEditorView.xaml](src/QueueSimulator.Desktop/Views/DistributionEditorView.xaml) allows either mean or rate entry. [DistributionEditorViewModel.cs](src/QueueSimulator.Desktop/ViewModels/DistributionEditorViewModel.cs) keeps `Rate` canonical and computes `ExponentialMean = 1 / Rate`; entering a mean sets `Rate = 1 / mean`. No sampler or engine code changed.

For stochastic runs, the preview reports offered load and per-server intensity separately:

```csharp
QueueingStabilityInfo load = config.GetStabilityInfo();
double offeredLoad = load.ArrivalRate / load.ServiceRatePerServer;
double rho = offeredLoad / ServerCount;
TrafficIntensityText = $"Offered load a = λ/μ = λ·E[S] = {offeredLoad:F4}; per-server traffic intensity ρ = a/C = {rho:F4}";
```

Stability wording comes from the existing analysis service. Manual input reports that offered load and steady-state stability are undefined for a finite supplied dataset.

## Run protection and navigation

[SimulationRunStatus.cs](src/QueueSimulator.Desktop/Services/SimulationRunStatus.cs) is registered as a singleton and distinguishes an actively executing background run from the engine's last event state. [DashboardViewModel.cs](src/QueueSimulator.Desktop/ViewModels/DashboardViewModel.cs) sets and clears this state around its asynchronous run. Setup blocks preparation while that run is active. If an initialized, completed, or partial run exists, preparation asks before replacing its configuration and results; declining leaves them intact. Successful preparation navigates to the Dashboard/Live Simulation view.

The navigation and run-state behavior is presentation coordination only. Queue models, configuration compatibility rules, event ordering, scheduling, samplers, calculations, termination behavior, manual example records, CSV parser, Gantt generation, and chart dependencies were not changed.

## Priority example verification

The existing **Priority preemption reference** example in `SimulationSetupViewModel.ManualExamples` was loaded and run in the built application. Its input is:

| Customer | Arrival | Service | Priority |
|---:|---:|---:|---:|
| 1 | 0 | 8 | 3 |
| 2 | 2 | 4 | 2 |
| 3 | 3 | 2 | 1 |
| 4 | 4 | 1 | 1 |

The run completed at `t = 15` minutes. Exact observed Gantt service segments were:

| Segment order | Customer | Start | End |
|---:|---:|---:|---:|
| 1 | 1 | 0 | 2 |
| 2 | 2 | 2 | 3 |
| 3 | 3 | 3 | 5 |
| 4 | 4 | 5 | 6 |
| 5 | 2 | 6 | 9 |
| 6 | 1 | 9 | 15 |

Equal-priority customers follow FCFS; customer 4 does not displace customer 3 at time 4. Existing event-ordering behavior continues to process departures before arrivals at an equal timestamp. Observed class statistics:

| Priority | Admitted / completed | Mean waiting | Mean response | Mean turnaround | Preemptions |
|---:|---:|---:|---:|---:|---:|
| 1 | 2 / 2 | 0.5 | 0.5 | 2 | 0 |
| 2 | 1 / 1 | 3 | 0 | 7 | 1 |
| 3 | 1 / 1 | 7 | 0 | 15 | 1 |

Run-level results were average waiting `2.75`, turnaround `6.5`, response `0.25`, service requirement `3.75`, time-weighted queue length `11/15 = 0.7333`, and utilization `100%`. The actual customer rows, Gantt, class statistics, and key result metrics are included in the screenshots below. A focused automated test also asserts the run metrics, Gantt intervals, and class means.

## Screenshots

All screenshots are captures from the built WPF application at 1366×768. The completed-run captures use the built-in priority reference dataset.

| Screen | Capture |
|---|---|
| Stochastic setup and defaults | ![Stochastic setup](artifacts/phase2/Setup-Stochastic.png) |
| Manual priority dataset | ![Manual setup with the reference rows](artifacts/phase2/Setup-Manual-Priority.png) |
| Completed Live Simulation | ![Completed Live Simulation](artifacts/phase2/Live-Simulation-Completed.png) |
| Customer results | ![Completed customer results](artifacts/phase2/Results-Completed.png) |
| Priority class results | ![Completed priority class results](artifacts/phase2/Results-Priority-Classes.png) |
| Gantt timeline | ![Completed Gantt timeline](artifacts/phase2/Analytics-Gantt.png) |
| Analytics overview | ![Completed analytics overview](artifacts/phase2/Analytics-Completed.png) |

## Verification

- Release build: **succeeded**, 0 errors. It emitted 9 `NU1701` package compatibility warnings for the existing OpenTK / SkiaSharp WPF packages targeting legacy .NET Framework assets.
- Full Release test suite: **167 passed, 0 failed, 0 skipped** (144 engine/core tests and 23 desktop tests). This was executed against the final Phase 2 build; no historical count was substituted.
- Added focused tests in [SetupViewModelTests.cs](tests/QueueSimulator.Desktop.Tests/SetupViewModelTests.cs) for reference-example outputs and Gantt segments, mode/horizon behavior, exponential mean/rate defaults, active-run protection, replacement confirmation, and navigation into Live Simulation.
- The Release executable opened and responded. UI Automation exercised manual-mode selection, example loading, preparation, simulation run, Results, and Analytics. The displayed completion time was `15.0000`; result tables and the Gantt timeline were visible in captured screenshots.

## Files changed

Application and test changes:

- `src/QueueSimulator.Desktop/App.xaml.cs`
- `src/QueueSimulator.Desktop/Services/SimulationRunStatus.cs` (new)
- `src/QueueSimulator.Desktop/ViewModels/DashboardViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/DistributionEditorViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs`
- `src/QueueSimulator.Desktop/Views/DistributionEditorView.xaml`
- `src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml`
- `src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml.cs`
- `tests/QueueSimulator.Desktop.Tests/SetupViewModelTests.cs`

Deliverables:

- `PHASE_2_IMPLEMENTATION_REPORT.md`
- Seven PNG screenshots in `artifacts/phase2/` listed above.

Generated `bin`/`obj` files were not added to the working changes. The Phase 2 changes are still uncommitted on `ui-ux-redesign`; the Phase 1 checkpoint history remains intact.

## Limitations and preservation confirmation

The full CSV file-dialog interaction was not repeated during the visual smoke test; its existing command, parser, and format were left unchanged. WPF diagnostic trace output was not separately captured, although the real views loaded, rendered, and navigated successfully. Screenshots were taken at the requested 1366×768 desktop size; other display scales were not exercised.

No simulation engine, queueing formula, scheduling algorithm, sampler, statistical calculation, manual dataset, Gantt generation, numerical assertion, or charting dependency was modified. Phase 2 stops here; no Phase 3 work or completion commit has been started.
