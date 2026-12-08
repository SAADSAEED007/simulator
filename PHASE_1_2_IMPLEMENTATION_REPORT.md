# Phase 1.2 — Global UI Design System and Shell Refinement

## Outcome

Implemented on branch `ui-ux-redesign`. No commit or remote push was made. The reviewed Phase 1.1 work remains in the working tree, including its `MainViewModel` changes and two navigation tests.

The shell retains the navy sidebar, QueueSimulator branding, vector icons, native Windows title bar, and four routes. Setup remains the default route and is visibly selected on startup. The selected state is bound to the current page and stays independent of keyboard focus; hover, pressed, selected, focused, and disabled navigation states have distinct styling.

The oversized outer white workspace card was removed. Pages now sit directly on a subtle cool gradient with consistent, lightly translucent cards, fine borders, and restrained shadows. Shared styles are applied to the four active views without changing their workflow structure. Existing inputs, tables, tabs, charts, commands, and bindings remain in place.

## Central resource dictionaries

`App.xaml` now merges the shared dictionaries in dependency order:

1. `src/QueueSimulator.Desktop/Resources/DesignTokens.xaml` — approved colors, semantic brushes, cool workspace and translucent glass gradients, spacing values, and corner radii.
2. `src/QueueSimulator.Desktop/Resources/Typography.xaml` — Segoe UI defaults and shared page, section, field, secondary, and metric text styles.
3. `src/QueueSimulator.Desktop/Resources/Controls.xaml` — primary, secondary, destructive, and navigation buttons; TextBox and ComboBox; dropdown items; CheckBox and RadioButton; card surfaces; GroupBox; ProgressBar; Expander; status text and indicator resources; ToolTip; and validation error states.
4. `src/QueueSimulator.Desktop/Resources/DataControls.xaml` — DataGrid, headers, rows, cells, tabs, and scrollbar sizing/thumb styling.

Key tokens include sidebar `#0F172A`, accent `#2563EB`, workspace `#F1F5F9`, text `#0F172A`, secondary text `#64748B`, border `#CBD5E1`, success `#10B981`, warning `#F59E0B`, and error `#EF4444`. Shared control heights are 38 DIP; page headings are 27, section headings 17, body 13, secondary copy 12, and metric values 26.

ComboBox keeps the WPF `PART_Popup` and `PART_EditableTextBox` parts and native ComboBox selection behavior. TextBox retains its content host and validation border state. DataGrid sorting, selection, editing, and keyboard interaction remain enabled as before.

## Files changed in Phase 1.2

- `src/QueueSimulator.Desktop/App.xaml` — resource dictionary merging.
- `src/QueueSimulator.Desktop/MainWindow.xaml` — direct gradient workspace and reduced shell inset.
- `src/QueueSimulator.Desktop/Resources/DesignTokens.xaml`
- `src/QueueSimulator.Desktop/Resources/Typography.xaml`
- `src/QueueSimulator.Desktop/Resources/Controls.xaml`
- `src/QueueSimulator.Desktop/Resources/DataControls.xaml`
- `src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml` — reduced outer padding.
- `src/QueueSimulator.Desktop/Views/DashboardView.xaml` — reduced outer padding.
- `src/QueueSimulator.Desktop/Views/ResultsView.xaml` — reduced outer padding.
- `src/QueueSimulator.Desktop/Views/AnalyticsView.xaml` — shared heading, metric, button, card, and spacing styles.
- `artifacts/phase1.2/screenshots/` — four final screen captures.
- `PHASE_1_2_IMPLEMENTATION_REPORT.md` — this report.

The pre-existing Phase 1.1 working-tree files remain uncommitted and were not removed or rewritten as part of this phase. No tests were changed or added in Phase 1.2.

## Build and tests

The normal Release output was held open by a responsive application process. That process was left running and undisturbed. The complete Release solution was built successfully into isolated per-project output directories with:

```text
dotnet build QueueSimulator.slnx --configuration Release --no-restore -p:OutputPath=bin/Release/phase1.2/
```

- Build: succeeded, 0 errors.
- Warnings: 9 `NU1701` compatibility warnings for the existing OpenTK 3.3.1, OpenTK.GLWpfControl 3.3.0, and SkiaSharp.Views.WPF 3.119.2 dependencies. The packages select .NET Framework assets for the `net10.0-windows` target; no new warning category was introduced by the resource dictionaries.
- Full test command: `dotnet test QueueSimulator.slnx --configuration Release --no-build --no-restore --verbosity minimal -p:OutputPath=bin/Release/phase1.2/`.
- Desktop: 17 passed, 0 failed, 0 skipped.
- Core and Engine: 144 passed, 0 failed, 0 skipped.
- Total: 161 passed, 0 failed, 0 skipped.

## Runtime and interaction verification

Launched the isolated Release build and navigated through all four routes. The pages loaded without a resource-resolution exception. Setup appeared selected on launch. Cost Analysis and Goodness of Fit were absent from the shell navigation.

Windows UI Automation checks confirmed:

- ComboBox opened with keyboard `Alt+Down` and closed with `Escape`.
- TextBox accepted keyboard focus.
- A temporary in-memory setup row could be added and selected; its first cell entered edit mode with `F2`, accepted its existing value through the UI Automation value pattern, and committed with Enter. No project data file was written.
- Dashboard controls that were unavailable before initialization remained disabled.
- Window resize succeeded.
- Current environment: 1366×768 desktop at 96 DPI (100% scale).

The UI was exercised at 100% scaling only; 125% and 150% display scaling were not tested. Four screenshots are linked below. Results and analytics show the empty initial-run state because the smoke check did not initialize a simulation.

### Screenshots

![Simulation Setup](artifacts/phase1.2/screenshots/setup.png)

![Live Simulation](artifacts/phase1.2/screenshots/live-simulation.png)

![Results](artifacts/phase1.2/screenshots/results.png)

![Analytics](artifacts/phase1.2/screenshots/analytics.png)

## Binding and runtime diagnostics

All four views loaded and rendered with the merged dictionaries, and no missing-resource or unhandled startup/navigation exception was observed. A debugger-level WPF binding trace listener was not attached, so silent binding path warnings were not exhaustively collected. A screenshot and UI Automation smoke check cannot establish the absence of every binding warning.

## Preservation and review state

No queueing model, engine, scheduling algorithm, distribution sampler, statistical calculation, termination rule, manual dataset, CSV import/export implementation, Gantt data generation, charting dependency, or numerical assertion was changed. The XAML edits are limited to shared visual resources, shell presentation, and small outer padding reductions. All 161 existing tests pass.

The branch remains `ui-ux-redesign`; all changes are uncommitted and no remote was contacted. Review this working tree and the screenshots before authorizing Phase 1.3.
