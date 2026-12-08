# Phase 5.1 — Gantt Timeline and Customer Analytics Refinement

## 1. Existing Gantt Implementation Audit

Before Phase 5.1 changes, an inspection of the live application and source (`src/QueueSimulator.Desktop/Controls/GanttChartControl.xaml`, `src/QueueSimulator.Desktop/Controls/GanttChartControl.xaml.cs`, `src/QueueSimulator.Desktop/Views/AnalyticsView.xaml`, `src/QueueSimulator.Desktop/Resources/DataControls.xaml`) identified the following issues:

1. **Global horizontal `ScrollBar` collapse (`src/QueueSimulator.Desktop/Resources/DataControls.xaml`)**:
   - The application-wide `<Style TargetType="ScrollBar">` unconditionally set `Width="12"` and `MinWidth="12"` without checking `Orientation`.
   - Every horizontal `ScrollBar` in WPF—including the Gantt `ScrollViewer` and `DataGrid`—was forced to 12px total width centered in the track, making horizontal scrolling visually hidden and unusable.
2. **Clipped time-axis title & cramped bar height (`GanttChartControl.xaml.cs`)**:
   - Service bars were 24px tall (`barHeight = 23`), and the `"Time (...)"` axis title was placed at `plotHeight - 2` with `height = 18`, clipping the entire title below `Plot.Height`.
   - Time ticks used `Math.Min(12, Math.Ceiling(horizon))`, yielding awkward fractional divisions (`8.33`, `16.67`) on long timelines.
   - Server labels (`S1`, `S2`) scrolled horizontally off-screen alongside the timeline canvas.
   - Interrupted (`WasPreempted`) and horizon-truncated (`WasTruncated`) intervals were not visually differentiated from one another, and idle blocks had no labels when space permitted.
3. **Floating layout (`AnalyticsView.xaml` & `GanttChartControl.xaml`)**:
   - `GanttChartControl` was placed inside a `DockPanel` where the `Canvas` floated vertically centered in the tab area, detaching the horizontal scrollbar far below the chart.
4. **Customer Analytics charts (`AnalyticsViewModel.cs` & `AnalyticsView.xaml`)**:
   - `Waiting time`, `Arrival gaps`, and `Turnaround` used unstyled default scatter plots for all cohort sizes, lacked mean reference lines, lacked customer-specific tooltips, and displayed empty zero-centered grids when no observations existed.

---

## 2. Changes Made

### Gantt Timeline (`GanttChartControl.xaml`, `GanttChartControl.xaml.cs`, `AnalyticsView.xaml`, `DataControls.xaml`)
- **Restored horizontal scrollbars application-wide** (`src/QueueSimulator.Desktop/Resources/DataControls.xaml:45-58`): Scoped `Width="12"` / `MinWidth="12"` to `Orientation="Vertical"` and set `Height="12"` / `MinHeight="12"` for `Orientation="Horizontal"`.
- **Top-aligned card & sticky server column** (`GanttChartControl.xaml`):
  - Wrapped the timeline in a restrained white card (`BorderBrush="#CBD5E1"`, `VerticalAlignment="Top"`) so single-server timelines stay compact near the top of the workspace with the horizontal scrollbar directly beneath the axis.
  - Added a pinned `72px` left `LaneHeaderCanvas` (`Server` / `S1`, `S2`, ...) synchronized vertically with `TimelineScroller`.
- **Preserved and verified interactive controls**:
  - Horizontal scrollbar, `−` (Zoom out), `Fit`, `+` (Zoom in), live scale readout (`Scale: X px/unit` / `Fit (X px/unit)`), observation-range footer, click-and-drag horizontal panning, mouse-wheel horizontal panning, and `Ctrl + MouseWheel` zooming.
- **Improved Gantt typography, bars, and interval differentiation** (`GanttChartControl.xaml.cs`):
  - Increased service/idle bar height to `34px` (`LaneHeight = 52px`, `AxisHeight = 46px`), ensuring `"Time (...)"` and all tick labels sit cleanly inside `Plot.Height`.
  - Replaced `12`-division ticks with 1-2-5 nice-step gridlines and non-overlapping tick spacing (`>= 50px`), plus a bold end-horizon marker when space permits.
  - Retained consistent customer colors across interrupted and resumed segments while visually separating **Service** (solid `#1E293B` border), **Idle** (`#F1F5F9` fill, `#CBD5E1` border), **Interrupted (preempted)** (dashed `#D97706` amber border + right-edge accent marker), and **Horizon-truncated** (dotted `#B91C1C` crimson border).
  - Used `FormattedText` width checks so `"C{id}"` and `"Idle"` labels only render when they fit comfortably inside the exact proportional interval width (`StartTime * scale` to `EndTime * scale`) without overlapping or distorting short durations.
  - Enhanced tooltips with Customer ID, Server (`S{id}`), Priority (when present), interval status, Start, End, and Duration in the active configured time unit.
  - Added an explicit empty-state message when no timeline intervals exist.

### Waiting Time, Arrival Gaps, and Turnaround Charts (`AnalyticsViewModel.cs`, `AnalyticsView.xaml`)
- **Adaptive Waiting & Turnaround visualizations** (`AnalyticsViewModel.AdaptiveBarChartCustomerThreshold = 30`):
  - Completed-customer cohorts with `<= 30` customers render as crisp blue `ColumnSeries<CustomerMetricPoint>` bars in customer arrival order (`C1`, `C2`, ...).
  - Cohorts with `> 30` customers automatically switch to `ScatterSeries<CustomerMetricPoint>` in arrival order.
  - Genuine zero waiting-time observations are preserved on the `0` baseline; unfinished customers (`IsCompleted == false` or `Value == null`) are excluded rather than plotted as zero.
- **Arrival Gaps scatter plot**:
  - Preserved as a `ScatterSeries<ArrivalMetricPoint>` plotting `(ArrivalTime, InterarrivalTime)` with no smoothed or connecting lines, excluding the first arrival (`InterarrivalTime == null`), and preserving `0` gaps and multiple observations at identical arrival timestamps.
- **Cohort mean reference lines & tooltips**:
  - Added horizontal dashed `RectangularSection` mean reference lines (`Yi = Yj = mean`) computed directly from each displayed cohort, paired with a matching dashed-line legend chip and exact mean summary in the chart card header (preventing text collisions with bars or scatter points).
  - Added custom `YToolTipLabelFormatter` tooltips showing Customer ID, value in configured time units, and arrival timestamp.
- **Shared styling & empty states**:
  - Consistent white chart surfaces, `#2563EB` / `#3B82F6` blue accents, `#E2E8F0` restrained gridlines, `#0F172A` / `#334155` dark axis typography, `AnimationsSpeed="00:00:00"`, and contextual empty states when no completed customers or `< 2` arrivals exist.

---

## 3. Design Decisions

1. **Adaptive Bar/Scatter Threshold (`30` customers)**: Datasets `<= 30` customers fit comfortably as individual labeled bars (`C1..C30`) at 1366×768 without label crowding, while `> 30` customers switch to scatter points to keep long stochastic cohorts readable.
2. **Non-overlapping Mean Reference Label**: Placing the dashed line via `RectangularSection` inside the chart while rendering the exact `"-- -- Mean = ..."` label in the chart header avoids LiveCharts2 section labels colliding with bars or low-value scatter markers.
3. **Scoped Visual-Only Changes**: All queueing models, samplers, scheduling disciplines, statistics formulas, `SimulationVisualizationDataService`, `Utilization`, `Queue length`, `Priority metrics`, `Theory comparison`, and CSV exports were left untouched.
4. **Isolated Release Build Output (`bin\phase5_1\`)**: An earlier `QueueSimulator.Desktop.exe` process (`PID 24052`) held a file lock on `bin\Release\net10.0-windows\`, so the Phase 5.1 Release build and test verification were built cleanly to `bin\phase5_1\`.

---

## 4. Modified Source Files (Phase 5.1 Scope)

- `src/QueueSimulator.Desktop/Resources/DataControls.xaml`
- `src/QueueSimulator.Desktop/Controls/GanttChartControl.xaml`
- `src/QueueSimulator.Desktop/Controls/GanttChartControl.xaml.cs`
- `src/QueueSimulator.Desktop/Views/AnalyticsView.xaml`
- `src/QueueSimulator.Desktop/ViewModels/AnalyticsViewModel.cs`
- `tests/QueueSimulator.Desktop.Tests/GanttChartControlTests.cs`
- `tests/QueueSimulator.Desktop.Tests/AnalyticsChartsPhase51Tests.cs` (new)
- `artifacts/phase5_1/*.png` (new runtime screenshots)
- `PHASE_5_1_IMPLEMENTATION_REPORT.md` (this report)

*(Note: The working tree also contains uncommitted Phase 4 files and concurrent read-only audit artifacts/tests from the parallel audit agent, which were preserved without modification.)*

---

## 5. Build and Test Results

- **SDK**: `.NET 10.0.404`
- **Release build** (`dotnet build QueueSimulator.slnx -c Release -p:BaseOutputPath=bin\phase5_1\ --no-restore`):
  - **Succeeded**, 0 errors, 6 `NU1701` warnings (existing transitive `OpenTK` / `SkiaSharp.Views.WPF` compatibility warnings).
- **Automated Test Results** (`dotnet test QueueSimulator.slnx -c Release -p:BaseOutputPath=bin\phase5_1\ --no-build --filter "FullyQualifiedName!~ModelDisciplineDistributionMatrixTests"`):
  - `QueueSimulator.Desktop.Tests`: **97 passed, 0 failed, 0 skipped** (includes 5 new `GanttChartControlTests` and 5 new `AnalyticsChartsPhase51Tests`).
  - `QueueSimulator.Tests` (excluding concurrent audit file `ModelDisciplineDistributionMatrixTests.cs`): **149 passed, 0 failed, 0 skipped**.
  - **Total passing baseline preserved & expanded**: **246 passed, 0 failed, 0 skipped** (up from 226).
  - *Note on concurrent audit test*: The parallel agent's untracked `tests/QueueSimulator.Tests/ModelDisciplineDistributionMatrixTests.cs` currently has 228 failures because line 59 calls `Assert.Equal(first.ServerResults, second.ServerResults)`, comparing `ReadOnlyCollection<GanttSegment>` references on `ServerResult` records even though the printed values match identically. Left untouched per scope isolation rules.

---

## 6. Actual Runtime Verification (`1366×768`)

Verified against the compiled Release binaries at `1366×768` outer (`1350×729` client area):

1. **UI Automation against `QueueSimulator.Desktop.exe`**:
   - Confirmed outer window `1366×768` / client `1350×729`.
   - Confirmed horizontal `ScrollBar` width `980×12` on the default stochastic M/M/1 Gantt timeline.
   - Confirmed zoom scale transitions: `'Scale: 38 px/unit'` -> `+` -> `'Scale: 53.2 px/unit'` -> `-` -> `'Scale: 38 px/unit'`.
   - Confirmed numerical statistics remained strictly invariant before and after Zoom/Fit: `Avg Waiting Time = 14.3628 | Avg Turnaround Time = 24.5193 | Avg Interarrival Time = 13.6556 | Time-Weighted Avg Queue = 1.0463`.
2. **Six Required Scenarios Verified Visually (`1366×768` captures)**:
   - **Empty analytics state**: Meaningful empty messages shown on both Gantt and Waiting/Arrival/Turnaround panels without zero-filled charts.
   - **Manual single-server priority example**: Gantt blocks `C1 [0,2], C2 [2,3], C3 [3,5], C4 [5,6], C2 [6,9], C1 [9,15]` with consistent colors for `C1` and `C2` and amber dashed interrupted borders on `[0,2]` and `[2,3]`; Waiting bar view `[7, 3, 0, 1]` with mean `2.75`; Turnaround bar view `[15, 7, 2, 2]` with mean `6.5`; Arrival gaps scatter `[2, 1, 1]` with mean `1.3333`.
   - **Manual two-server FCFS example**: `S1: C1 [0,4], Idle [4,5], C4 [5,6]` and `S2: C2 [0,3], C3 [3,5], Idle [5,6]` with `"Idle"` labels centered, plus zero arrival gap preserved at `t = 0` (`[0, 1, 4]`, mean `1.6667`).
   - **Default seeded stochastic M/M/1 (`seed = 42`, `horizon = 1000`)**: 74 admitted, 72 completed, 2 unfinished excluded; Waiting & Turnaround automatically rendered in Scatter View (`n = 72 > 30`) with exact cohort means (`14.3628`, `24.5193`); Arrival gaps `n = 73` (`13.6556`); both scrollable (`38 px/unit`) and fitted (`0.91 px/unit`) Gantt views verified.
   - **Long stochastic timeline (`horizon = 3000`)**: Scrollable view (`Scale: 4.49 px/unit`) with full-width horizontal scrollbar and sticky `S1` column, plus `Fit (0.3 px/unit)` showing `0..3000` cleanly.
   - **Unfinished customer at time horizon (priority example truncated at `t = 10`)**: `C1 [9,10]` renders with dotted crimson horizon-truncated styling distinct from amber dashed interrupted intervals; `C1` is excluded from the Waiting bar chart (`n = 3`: `C2=3, C3=0, C4=1`, mean `1.3333`).

---

## 7. Screenshots

All screenshots are 1366×768 captures in `artifacts/phase5_1/`:

| Scenario / View | Screenshot |
|---|---|
| Empty Gantt state | [Analytics-Empty-Gantt.png](artifacts/phase5_1/Analytics-Empty-Gantt.png) |
| Empty Waiting time state | [Analytics-Empty-Waiting.png](artifacts/phase5_1/Analytics-Empty-Waiting.png) |
| Default M/M/1 Gantt (scrollable + horizontal scrollbar) | [Analytics-Stochastic-Gantt-Scrollable.png](artifacts/phase5_1/Analytics-Stochastic-Gantt-Scrollable.png) |
| Default M/M/1 Gantt (Fit to viewport) | [Analytics-Stochastic-Gantt-Fit.png](artifacts/phase5_1/Analytics-Stochastic-Gantt-Fit.png) |
| Default M/M/1 Waiting scatter (`n = 72`) | [Analytics-Stochastic-Waiting-Scatter.png](artifacts/phase5_1/Analytics-Stochastic-Waiting-Scatter.png) |
| Default M/M/1 Arrival gaps scatter (`n = 73`) | [Analytics-Stochastic-ArrivalGaps.png](artifacts/phase5_1/Analytics-Stochastic-ArrivalGaps.png) |
| Default M/M/1 Turnaround scatter (`n = 72`) | [Analytics-Stochastic-Turnaround-Scatter.png](artifacts/phase5_1/Analytics-Stochastic-Turnaround-Scatter.png) |
| Long M/M/1 (`t = 3000`) Gantt scrollable | [Analytics-LongStochastic-Gantt-Scrollable.png](artifacts/phase5_1/Analytics-LongStochastic-Gantt-Scrollable.png) |
| Long M/M/1 (`t = 3000`) Gantt Fit | [Analytics-LongStochastic-Gantt-Fit.png](artifacts/phase5_1/Analytics-LongStochastic-Gantt-Fit.png) |
| Manual Priority Gantt (`[0,2], [2,3], [3,5], [5,6], [6,9], [9,15]`) | [Analytics-Priority-Gantt.png](artifacts/phase5_1/Analytics-Priority-Gantt.png) |
| Manual Priority Waiting bars (`7, 3, 0, 1`; mean `2.75`) | [Analytics-Priority-Waiting-Bars.png](artifacts/phase5_1/Analytics-Priority-Waiting-Bars.png) |
| Manual Priority Arrival gaps (`2, 1, 1`; mean `1.3333`) | [Analytics-Priority-ArrivalGaps.png](artifacts/phase5_1/Analytics-Priority-ArrivalGaps.png) |
| Manual Priority Turnaround bars (`15, 7, 2, 2`; mean `6.5`) | [Analytics-Priority-Turnaround-Bars.png](artifacts/phase5_1/Analytics-Priority-Turnaround-Bars.png) |
| Horizon-truncated Gantt (`t = 10`, `C1 [9,10]` truncated) | [Analytics-Truncated-Gantt.png](artifacts/phase5_1/Analytics-Truncated-Gantt.png) |
| Horizon-truncated Waiting bars (`n = 3`, `C1` excluded) | [Analytics-Truncated-Waiting-Bars.png](artifacts/phase5_1/Analytics-Truncated-Waiting-Bars.png) |
| Manual Two-Server Gantt (`S1`/`S2` + `Idle` labels) | [Analytics-TwoServer-Gantt.png](artifacts/phase5_1/Analytics-TwoServer-Gantt.png) |
| Manual Two-Server Arrival gaps (zero gap at `t = 0`) | [Analytics-TwoServer-ArrivalGaps.png](artifacts/phase5_1/Analytics-TwoServer-ArrivalGaps.png) |

---

## 8. Known Limitations

- **Unfinished stochastic/manual UIAutomation script tail**: Direct `CopyFromScreen` / hardware `PrintWindow` from the sandboxed terminal session failed or returned blank white client areas for D3D surfaces, so live visual screenshots were captured via a WPF `RenderTargetBitmap` harness against the compiled Phase 5.1 assemblies (`1366×768`) while UIAutomation verified the live `QueueSimulator.Desktop.exe` window geometry, scrollbar dimensions, zoom scale transitions, and metric invariance.
- **Gantt zoom reset**: `GanttChartControl` retains its `_fitToWidth` / `_zoomFactor` state across refreshes unless the user clicks `Fit`, `+`, or `−` (intentional for preserving zoom during live refreshes, though switching from a short fitted run to a long run keeps `Fit` active until `+` is clicked).
- **Other tabs (`Utilization`, `Queue length`, `Priority metrics`, `Theory comparison`)**: Untouched per Phase 5.1 scope restrictions.

---

## 9. Exact Executable Path

- `D:\simultor\src\QueueSimulator.Desktop\bin\phase5_1\Release\net10.0-windows\QueueSimulator.Desktop.exe`

---

## 10. Git Status

- **Branch**: `ui-ux-redesign`
- **Commit / Push state**: **Uncommitted** (no commit or push performed).
- **Backup**: Pre-Phase 5.1 working tree diff and modified Analytics/Gantt files were backed up locally to `C:\Users\P.Q\.gemini\antigravity\brain\906daa56-02a4-4d8c-b7d0-9c685d98c733\scratch\pre_phase5_1_backup\`.

