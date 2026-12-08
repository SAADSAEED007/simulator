# Phase 5.2 — Analytics Final Refinement

## 1. Changes Implemented

All Phase 5.2 changes were scoped exclusively to the Analytics page (`src/QueueSimulator.Desktop/Views/AnalyticsView.xaml`, `src/QueueSimulator.Desktop/ViewModels/AnalyticsViewModel.cs`) and Analytics unit tests (`tests/QueueSimulator.Desktop.Tests/AnalyticsPhase52Tests.cs`), preserving the approved Gantt timeline, simulation engine, samplers, scheduling disciplines, theoretical formulas, Setup, Live Simulation, Results, and CSV exports.

### Server Utilization Tab
- **0%–100% percentage axis**: Formatted vertical axis ticks as percentages (`0%`, `20%`, `40%`, `60%`, `80%`, `100%`) with `MaxLimit = 1.1` headroom so top bar labels never clip, while retaining raw `[0, 1]` fraction values in `ColumnSeries<double>` for existing API/test compatibility.
- **Bar data labels & tooltips**: Added percentage labels above each bar (`F2` precision, e.g., `73.14%`, `83.33%`) and formatted hover tooltips as `S{id}: XX.XX%`.
- **Consistent card & empty state**: Placed the chart in a styled white card (`#CBD5E1` border, `CornerRadius="8"`) with single/multi-server title, overall capacity utilization summary, `AnimationsSpeed="00:00:00"`, and a contextual empty state when no observations exist.

### Waiting Time, Arrival Gaps, and Turnaround Tabs
- **Fixed retained horizontal axis range**: Explicitly assigned `MinLimit` and `MaxLimit` on `WaitingXAxes`, `TurnaroundXAxes`, and `ArrivalXAxes` during `Refresh()` (`[-0.5, n - 0.5]` for bar cohorts, `[0.5, n + 0.5]` for scatter cohorts, `[-xPad, maxArrival + xPad]` for arrival gaps) so prior `ZoomMode="X"` pan/zoom bounds never clip or hide newly refreshed customers.
- **Unclipped zero-valued scatter markers**: Used negative axis padding (`CreateUnclippedNonNegativeAxis`) paired with a tick labeler that suppresses negative tick labels (`value < -1e-9 ? string.Empty : ...`) on scatter Y-axes and Arrival Gaps X-axis so points at `Y = 0` and `(0, 0)` render as complete, unclipped circles.
- **Preserved behavior**: Adaptive Bar (`n <= 30`) / Scatter (`n > 30`) switching, arrival-order cohorts excluding unfinished customers, genuine zero waits/gaps, mean reference lines with non-overlapping header swatches, and custom tooltips remain intact.

### Queue Length Tab
- **Preserved step history & customer axis**: Kept exact `StepLineSeries<ObservablePoint>` (`GeometrySize = 0`, no smoothing) over `[0, ObservationHorizon]` with vertical axis labeled `Waiting customers (count)` and `MinStep = 1`.
- **Subtle area shading & Lq reference line**: Styled the step curve with `#2563EB` stroke and translucent blue area fill (`SKColor(37, 99, 235, 36)`), added a horizontal dashed reference line at `Yi = Yj = TimeWeightedAverageQueueLength`, and displayed `Time-weighted mean Lq = ... customers | Peak queue = ...` with a matching dashed swatch in the card header.
- **Empty state & card layout**: Wrapped in the shared white card with empty state when no queue history exists.

### Priority Metrics Tab
- **Fixed clipped Y-axis titles**: Replaced the stacked vertical layout with side-by-side 2-column chart cards (`Mean Waiting Time by Priority Class` and `Mean Turnaround Time by Priority Class`) and concise Y-axis titles (`Mean wait ({TimeUnitLabel})`, `Mean turnaround ({TimeUnitLabel})`, `NameTextSize = 12.5`), eliminating Y-axis title clipping at `1366×768` and maximized viewports.
- **Consistent class colors & legend**: Assigned deterministic priority-class colors (`P1` Royal Blue `#2563EB`, `P2` Amber `#D97706`, `P3` Emerald `#059669`, `P4` Violet `#7C3AED`, `P5+` Crimson `#DC2626`) consistently across both charts via `PointMeasured`, paired with matching legend chips above the cards showing sample counts (`P1 (Highest) · n=...`).
- **Unavailable classes excluded**: Classes with `0` completed customers are omitted from bars and noted in the summary text rather than plotted as zero; added an empty-state panel when no priority customers have completed.

### Theory Comparison Tab
- **Readable model, discipline, and stability labels**: Mapped raw identifiers (`MM1`, `MG1`, `GG1`, `MMC`, `MGC`, `GGC`, `FirstComeFirstServed`, `PreemptivePriority`, `Stable`, etc.) to readable names (`M/M/1`, `M/G/1`, `First-Come, First-Served (FCFS)`, `Preemptive-Resume Priority`, `Stable (ρ < 1)`).
- **Structured summary card**: Displays model, server count, scheduling discipline, stability status, method badge, effective moments (`E[A]`, `Var(A)`, `E[S]`, `Var(S)`, `ρ`), and an explicit note that finite simulation results may differ from steady-state theoretical values.
- **Consistent percentages, percentage-point (`pp`) differences, and em dashes**:
  - Formatted probability and utilization metrics (`Overall capacity utilization`, `Probability system empty`, `Arrival-based initial waiting probability`, `Fraction of time all servers are busy`) as percentages (`XX.XX%`), their signed/absolute differences in percentage points (`±X.XX pp`), and their relative error as `%`.
  - Displayed unavailable values as `—` (em dash) with explicit `Reference type` (`Exact`, `Approximate`, `Unavailable`, `No finite steady state`) and explanatory `Limitations & notes`.
  - Adjusted `DataGrid` `ColumnHeaderHeight="48"`, `RowHeight="NaN"`, `MinRowHeight="38"`, wrapped headers/cells, and wider column widths so headers and metric names are not truncated or misaligned.

### Gantt Timeline
- **Preserved unchanged**: `GanttChartControl.xaml` and `GanttChartControl.xaml.cs` were not modified.

---

## 2. Modified and Added Files (Phase 5.2 Scope)

- `src/QueueSimulator.Desktop/ViewModels/AnalyticsViewModel.cs` (modified)
- `src/QueueSimulator.Desktop/Views/AnalyticsView.xaml` (modified)
- `tests/QueueSimulator.Desktop.Tests/AnalyticsPhase52Tests.cs` (new — 6 unit tests)
- `artifacts/phase5_2/before/*.png` (5 pre-Phase 5.2 reference captures)
- `artifacts/phase5_2/after/*.png` (15 post-Phase 5.2 captures)
- `PHASE_5_2_IMPLEMENTATION_REPORT.md` (this report)

*(Pre-Phase 5.2 backups were saved locally outside the repository at `C:\Users\P.Q\.gemini\antigravity\brain\906daa56-02a4-4d8c-b7d0-9c685d98c733\scratch\pre_phase5_2_backup\`. Concurrent Codex/Phase 4B files in the working tree were left untouched.)*

---

## 3. Before and After Screenshots

### Before (Pre-Phase 5.2 Baseline at 1366×768)
| View | Screenshot |
|---|---|
| Default M/M/1 Utilization (`0..1` decimals, no `%` labels) | [Before-MM1-Utilization.png](artifacts/phase5_2/before/Before-MM1-Utilization.png) |
| Default M/M/1 Queue length (bare chart, no `Lq` reference line) | [Before-MM1-QueueLength.png](artifacts/phase5_2/before/Before-MM1-QueueLength.png) |
| Priority metrics (clipped Y-axis `"Turnaround (Minute"`, single color) | [Before-Priority-Metrics.png](artifacts/phase5_2/before/Before-Priority-Metrics.png) |
| Default M/M/1 Theory comparison (raw names, truncated headers, `0.731402` decimals) | [Before-MM1-Theory.png](artifacts/phase5_2/before/Before-MM1-Theory.png) |
| M/G/1 Uniform + Priority Theory (`Unavailable` text, raw identifiers) | [Before-MG1-Uniform-Theory.png](artifacts/phase5_2/before/Before-MG1-Uniform-Theory.png) |

### After (Phase 5.2 Refined at 1366×768 and 1920×1040 Maximized)
| Scenario / View | Screenshot |
|---|---|
| Empty Utilization state (`1366×768`) | [After-Empty-Utilization.png](artifacts/phase5_2/after/After-Empty-Utilization.png) |
| Empty Queue length state (`1366×768`) | [After-Empty-QueueLength.png](artifacts/phase5_2/after/After-Empty-QueueLength.png) |
| Default M/M/1 Utilization (`0%–100%`, `73.14%` bar label) | [After-MM1-Utilization.png](artifacts/phase5_2/after/After-MM1-Utilization.png) |
| Default M/M/1 Waiting scatter (`n = 72`, unclipped `Y = 0` dots) | [After-MM1-Waiting-Unclipped.png](artifacts/phase5_2/after/After-MM1-Waiting-Unclipped.png) |
| Default M/M/1 Queue length (blue area, `Lq = 1.0463` dashed line) | [After-MM1-QueueLength.png](artifacts/phase5_2/after/After-MM1-QueueLength.png) |
| Default M/M/1 Theory comparison (`1366×768`, readable names, `%` & `pp`) | [After-MM1-Theory.png](artifacts/phase5_2/after/After-MM1-Theory.png) |
| Default M/M/1 Theory comparison (`1920×1040` maximized layout) | [After-MM1-Theory-Maximized.png](artifacts/phase5_2/after/After-MM1-Theory-Maximized.png) |
| Built-in Priority metrics (side-by-side cards, unclipped Y-axes, matched class colors) | [After-Priority-Metrics.png](artifacts/phase5_2/after/After-Priority-Metrics.png) |
| Built-in Priority Gantt timeline (preserved Phase 5.1 control) | [After-Priority-Gantt-Preserved.png](artifacts/phase5_2/after/After-Priority-Gantt-Preserved.png) |
| Built-in Two-Server Utilization (`S1: 83.33%`, `S2: 83.33%`) | [After-TwoServer-Utilization.png](artifacts/phase5_2/after/After-TwoServer-Utilization.png) |
| Built-in Two-Server Arrival gaps (unclipped `(0, 0)` marker) | [After-TwoServer-ArrivalGaps-Unclipped.png](artifacts/phase5_2/after/After-TwoServer-ArrivalGaps-Unclipped.png) |
| Stochastic M/G/1 Uniform + Priority: Priority metrics (`P1` blue, `P2` amber, `P3` emerald) | [After-MG1-Uniform-Priority.png](artifacts/phase5_2/after/After-MG1-Uniform-Priority.png) |
| Stochastic M/G/1 Uniform + Priority: Theory comparison (`—` unavailable wait/turnaround, `%`/`pp` utilization) | [After-MG1-Uniform-Theory.png](artifacts/phase5_2/after/After-MG1-Uniform-Theory.png) |
| Long M/M/1 (`t = 3000`, `n = 277`) Waiting scatter | [After-LongRun-Waiting-Scatter.png](artifacts/phase5_2/after/After-LongRun-Waiting-Scatter.png) |
| Long M/M/1 (`t = 3000`, `Peak = 10`) Queue length | [After-LongRun-QueueLength.png](artifacts/phase5_2/after/After-LongRun-QueueLength.png) |

---

## 4. Build Results

Isolated Release build using `--artifacts-path D:\simultor_phase5_2_build` (matching Phase 4B convention to avoid locking any existing running process):

```text
dotnet build QueueSimulator.slnx --configuration Release --no-restore --artifacts-path D:\simultor_phase5_2_build
```

- **Build status**: **Succeeded** — **0 errors**, **9 `NU1701` warnings** (existing transitive `OpenTK`, `OpenTK.GLWpfControl`, and `SkiaSharp.Views.WPF` compatibility warnings).

---

## 5. Complete Automated Test Results (Unfiltered)

Executed against the complete solution without any test filters:

```text
dotnet test QueueSimulator.slnx --configuration Release --no-build --artifacts-path D:\simultor_phase5_2_build --verbosity minimal
```

| Test Assembly | Passed | Failed | Skipped | Total | Notes |
|---|---:|---:|---:|---:|---|
| `QueueSimulator.Desktop.Tests.dll` | **106** | **0** | **0** | **106** | Includes all 6 new `AnalyticsPhase52Tests`, all `GanttChartControlTests`, `AnalyticsChartsPhase51Tests`, `AnalyticsUtilizationTests`, `ResultsViewModelTests`, `LiveSimulationTests`, `SetupViewModelTests`, `SetupValidationRegressionTests`, `MainNavigationTests`, and `CostAnalysisViewModelTests`. |
| `QueueSimulator.Tests.dll` | **387** | **1** | **0** | **388** | 387 passed. **1 failure** in concurrent `QueueingAnalysisTests.StableNonMarkovSingleServerPriorityProvidesOnlyExactEmptyProbability` (`tests/QueueSimulator.Tests/QueueingAnalysisTests.cs:520`): `Uniform(8,12)` arrival (mean 10) and `Uniform(6,10)` service (mean 8) produce `TrafficIntensity = 0.8` and `ProbabilitySystemEmpty = 0.2`, whereas line 520 asserts `Assert.Equal(.2, V(result.TrafficIntensity))` and line 521 asserts `Assert.Equal(.8, V(result.ProbabilitySystemEmpty))`. Left untouched per scope rules not to modify Codex's files or `QueueingAnalysisTests`. |
| **Total** | **493** | **1** | **0** | **494** | All 106 Desktop tests pass; 493 total tests pass. |

---

## 6. Runtime Verification Evidence

We explicitly distinguish **live executable verification** from **snapshot-harness rendering**:

1. **Live Executable Verification (`D:\simultor_phase5_2_build\bin\QueueSimulator.Desktop\release\QueueSimulator.Desktop.exe`)**:
   - Exercised via Windows UI Automation (`VerifyPhase52LiveExe.ps1`) against the running Release executable at **1366×768 outer (`1350×729` client)** and **Maximized (`1382×784` outer, `1366×745` client)**:
     - Verified empty Analytics state messages on `Utilization` (`"No server utilization observations..."`) and `Queue length` (`"No queue-length observations..."`).
     - Prepared and ran the default stochastic M/M/1 configuration in `Fast` mode via UI controls, navigated to `Analytics`, and verified live rendered text across tabs: `73.14%` utilization, `Observation range: 0 to 1000 Minutes` on Gantt, `Scatter View (n = 72)` on Waiting time, `Time-weighted mean Lq = 1.0463` on Queue length, and `M/M/1` / `First-Come, First-Served (FCFS)` on Theory comparison.
     - Maximized the live window (`SW_MAXIMIZE`) and verified Theory comparison layout and table rows remained rendered and accessible.
2. **Snapshot-Harness Visual Rendering (`SnapshotHarness` `RenderTargetBitmap` at `1366×768` and `1920×1040`)**:
   - Because `Graphics.CopyFromScreen` fails in the sandboxed background session (`Win32Exception: The handle is invalid`) and D3D `PrintWindow` renders blank white client frames without an interactive unlocked desktop, all 15 "after" and 5 "before" visual PNGs were captured using a WPF `RenderTargetBitmap` harness over the exact Phase 5.2 compiled `MainWindow` and `App` resources across all 6 required scenarios (empty state, default M/M/1, built-in priority, built-in two-server FCFS, stochastic M/G/1 Uniform + priority, and `t = 3000` long run).

---

## 7. Remaining Limitations

- **Concurrent `QueueingAnalysisTests.cs:520` assertion**: One failure remains in `QueueSimulator.Tests` from Codex's concurrent `StableNonMarkovSingleServerPriorityProvidesOnlyExactEmptyProbability` test where `TrafficIntensity` (`0.8`) and `ProbabilitySystemEmpty` (`0.2`) expectations appear swapped; intentionally untouched per Phase 5.2 scope isolation.
- **Interactive DWM desktop capture**: Visual PNG captures were rendered via `RenderTargetBitmap` in `SnapshotHarness` rather than desktop `CopyFromScreen`, though UI Automation verified the actual running `QueueSimulator.Desktop.exe` at `1366×768` and maximized.
- **Theory comparison horizontal scrolling at 1366×768**: Because the Theory comparison table includes 9 rich informational columns (`Metric`, `Simulated`, `Theory / approx.`, `Reference type`, `Signed diff.`, `Absolute diff.`, `Relative error`, `Cohort / observation window`, `Limitations & notes`), `Cohort / observation window` and `Limitations & notes` require horizontal scrolling at `1366×768` (while fitting without horizontal scrolling at `1920×1040` maximized).

---

## 8. Git Status

- **Branch**: `ui-ux-redesign`
- **Commit / Push state**: **Uncommitted**; no commits or pushes were performed.

---

## 9. Exact Executable Path

- `D:\simultor_phase5_2_build\bin\QueueSimulator.Desktop\release\QueueSimulator.Desktop.exe`

