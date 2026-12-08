# Phase 5.3 — Setup, Results and Academic Corrections

**Date:** 8 December 2026  
**Project:** `D:\simultor`  
**Branch:** `ui-ux-redesign`  
**State:** Uncommitted for review; no push.

## Scope and preservation

Implemented the approved Phase 5.3 corrections and retained the concurrent Phase 5.2 Analytics work. Analytics and Gantt source files were not edited by this phase. `ResultsViewModel.cs` and `ResultsView.xaml` had pre-existing Phase 5.2 changes; after approval, I added narrowly scoped service-statistic and Results semantics/table refinements while preserving the existing changes.

Your clarification overrides the formula-guidance paragraphs in the pasted brief: Setup now adds **no distribution formulas, formula tooltips, or mathematical explanation panels**. The arrival selector alone labels Exponential as **“Exponential (Poisson arrivals)”**; the service selector remains **“Exponential.”** Existing inverse sampling, rate/mean input, validation, and unit conversion are unchanged.

## Implemented changes

### Setup and manual mode

- Added an arrival-aware distribution display option in `DistributionEditorViewModel`; the underlying `DistributionType.Exponential` value and sampler configuration are unchanged.
- Shortened the discipline option to **“Preemptive priority”** and added a tooltip explaining interruption/resume behavior and that priority 1 is highest.
- Made manual input mode show **Manual execution settings**, hide the irrelevant stochastic queue-model selector/instruction and distribution editors, and expose its own editable server count.
- Added `ManualServerCount`, separate from stochastic `ServerCount`, so changing manual server count does not overwrite the stochastic configuration when switching modes. Manual configurations with multiple servers use a compatible multi-server model context; the supplied manual rows still determine arrivals and service requirements.
- Preserved manual FCFS/priority, example data, input rows, and the existing rule that unused stochastic distributions and stochastic priority weights are not validated in manual mode.
- Probability validation continues to reject non-finite/negative entries and totals outside the existing `1e-12` tolerance. It does not normalize or round values. WPF numeric TextBox binding uses the current UI culture; the engine and exports retain invariant numeric serialization.

### Priority-wise service requirement and class rows

- Added nullable `PriorityStatistics.AverageRequiredServiceDuration`.
- `StatisticsCollector` computes it from each priority class’s **all admitted customers**, including unfinished customers, by averaging each customer’s original `ServiceDuration` once. Interrupted work is neither elapsed-service substituted nor double-counted across Gantt segments. Empty configured stochastic classes are emitted with zero admissions and null averages.
- Added **Mean service requirement** to the Priority classes Results table and priority CSV export. The table describes the cohort: service requirement covers all admitted customers, while waiting/response/turnaround averages use completed customers.

### Results and theory

- Corrected the response-time definition to state that it is a completed-customer average.
- Results displays initial-wait, any-wait, empty-system, and all-servers-busy probabilities as percentages; utilization remains a percentage. Unavailable values remain unavailable and observed zero values remain `0.0000`/`0.00 %` as applicable.
- Removed the selected time unit from average queue length; queue length and system population are counts of customers. The queue description now reads “waiting customers.”
- Narrowed the priority table columns so the complete priority table fits at the tested window size. This also removes its horizontal scrollbar, which was the grey bar visible at the bottom of the table. The customer detail table still scrolls horizontally because it contains substantially more columns.
- For stable priority models with one work-conserving server, the theory service now returns exact aggregate `P₀ = 1 − ρ`. Priority wait probability and waiting/queue/population theory remain unavailable outside the supported M/M/1 class formulas. Multi-server priority P₀ remains unavailable. Normal-input classifications continue to reflect the sampler’s effective-moment approximation.
- The Results summary panel is scrollable vertically when its rows exceed the available height; no separate floating rectangle remained in the final priority table screenshot after its columns were narrowed.

## Focused tests

Added or extended tests for:

- Priority service requirement on the verified preemption case; interrupted and unfinished customers; configured classes with no arrivals; and CSV export header.
- Mean/rate-safe arrival/service selector display names and short priority label.
- Manual server count independent from stochastic server count across mode switches.
- Priority probability sums and recovery on an invalid sum.
- Stable non-Markov single-server priority P₀ with other unsupported theory still unavailable.
- Positive-truncated Normal moment/sample finiteness over a wide numerical scale.
- Results probability percentage formatting and priority service means.

Existing tests already cover simultaneous arrivals/departures, deterministic event ordering, priority preemption/resumption, and horizon truncation. They were retained rather than duplicated.

## Verification

Restore and all build/test outputs used an isolated artifacts directory:

```text
D:\simultor_phase53_build_20261208
```

| Check | Result |
|---|---|
| `dotnet restore QueueSimulator.slnx` | Succeeded |
| Release build | Succeeded; 0 errors; 6 NU1701 package compatibility warnings |
| Engine tests | 388 passed, 0 failed, 0 skipped |
| Desktop tests | 106 passed, 0 failed, 0 skipped |
| Total | **494 passed, 0 failed, 0 skipped** |

NU1701 warnings are for existing OpenTK, OpenTK.GLWpfControl and SkiaSharp WPF assets restored from .NET Framework target assets for `net10.0-windows`; this phase did not change dependencies.

### Runtime screenshots

Screenshots were captured using Windows `PrintWindow` from the final executable:

- [Stochastic Setup with “Exponential (Poisson arrivals)”](artifacts/phase5_3/Stochastic-Setup-Poisson.png)
- [Manual Setup, one server](artifacts/phase5_3/Manual-Single-Server.png)
- [Manual Setup, three servers](artifacts/phase5_3/Manual-Multi-Server.png)
- [Priority Results with class service requirements](artifacts/phase5_3/Priority-Results.png)
- [Results summary](artifacts/phase5_3/Results-Summary.png)

The built-in four-customer priority reference ran in the app to completion: 4 admitted, 4 completed, 15 simulation minutes; the displayed class service requirements were 1.5, 4.0, and 8.0 minutes. The narrowed priority table fits without a horizontal scrollbar at the captured window size. Manual one- and three-server Setup states were inspected in the running app; automated engine tests cover actual manual execution and server behavior.

**Exact final executable:**

```text
D:\simultor_phase53_build_20261208\bin\QueueSimulator.Desktop\release\QueueSimulator.Desktop.exe
```

## Backup

Created `D:\simultor_phase53_backup_20261208` and synchronized it after the source/test/report/screenshot edits, including `.git` metadata. At final verification, source and backup each contained **6,354 files totaling 13,672,541,321 bytes**. Robocopy reported no failed or mismatched copies. SHA-256 comparisons for 10 key changed source/test files reported **0 mismatches**.

## Git state and file ownership

The branch remains `ui-ux-redesign`. Nothing was committed or pushed. The working tree is intentionally still dirty with the prior Phase 4B work, Phase 5.2 work, and the Phase 5.3 changes. Existing Analytics/Gantt work remains present and unmodified by this phase.

Phase 5.3 source/test changes:

- `src/QueueSimulator.Core/Abstractions/IStatisticsCollector.cs`
- `src/QueueSimulator.Core/Models/PriorityStatistics.cs`
- `src/QueueSimulator.Desktop/Services/CsvExportService.cs`
- `src/QueueSimulator.Desktop/ViewModels/DistributionEditorViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/ResultsViewModel.cs` (narrow changes on top of concurrent changes)
- `src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs`
- `src/QueueSimulator.Desktop/Views/DistributionEditorView.xaml`
- `src/QueueSimulator.Desktop/Views/ResultsView.xaml` (narrow changes on top of concurrent changes)
- `src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml`
- `src/QueueSimulator.Engine/Analysis/QueueingAnalysisService.cs`
- `src/QueueSimulator.Engine/Simulation/DiscreteEventSimulationEngine.cs`
- `src/QueueSimulator.Engine/Simulation/StatisticsCollector.cs`
- `tests/QueueSimulator.Desktop.Tests/ResultsViewModelTests.cs`
- `tests/QueueSimulator.Desktop.Tests/SetupValidationRegressionTests.cs`
- `tests/QueueSimulator.Tests/DistributionSamplingTests.cs`
- `tests/QueueSimulator.Tests/PreemptivePriorityTests.cs`
- `tests/QueueSimulator.Tests/QueueingAnalysisTests.cs`
- `artifacts/phase5_3/*.png`
- `PHASE_5_3_IMPLEMENTATION_REPORT.md`

## Remaining limitations

- The priority theoretical class results remain M/M/1-only; other priority model-specific waits and class means are explicitly unavailable.
- Normal effective moments use the existing numerical truncated-Normal CDF approximation; this phase added a broad finite-range regression case but did not replace the sampler algorithm.
- The customer detail table requires horizontal scrolling at the tested window width; only the priority table was compacted to fit.
- The report’s Git status is a snapshot and includes concurrent Phase 5.2 changes; review current `git status` before any later commit.
