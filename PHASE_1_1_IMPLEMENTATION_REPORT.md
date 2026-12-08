# Phase 1.1 — Application Shell and Navigation Redesign

## Status

Implemented on local branch `ui-ux-redesign`. The changes are uncommitted and ready for review. No remote was contacted.

## Design and behavior changes

- Reworked the application shell palette around the requested slate sidebar, blue accent, light workspace, translucent content surface, and status colors.
- Kept the native Windows title bar. The shell now uses a 232-pixel sidebar, a QueueSimulator mark and “Discrete Event Simulation” subtitle, vector path icons, rounded navigation states, and a contained glass-like workspace surface.
- The four primary routes appear in this order: Simulation Setup, Live Simulation, Results, Analytics. Simulation Setup is now the startup page.
- Cost Analysis and Goodness of Fit no longer have shell navigation commands or buttons. Their views, view models, DI registrations, engine services, and test code were not deleted.
- Added page-selection properties to `MainViewModel` so the active route is reflected in the navigation styling.

## Files changed

- `src/QueueSimulator.Desktop/App.xaml` — shell palette and navigation control styling.
- `src/QueueSimulator.Desktop/MainWindow.xaml` — shell layout, branding, four-route navigation, startup window sizing, and content surface.
- `src/QueueSimulator.Desktop/ViewModels/MainViewModel.cs` — Setup startup, four route selection states, and removal of Cost Analysis / Goodness of Fit shell commands.
- `tests/QueueSimulator.Desktop.Tests/MainNavigationTests.cs` — two tests for startup route, available shell commands, and selection updates.
- `PHASE_1_1_IMPLEMENTATION_REPORT.md` — this report.

`DEVELOPMENT_READINESS_REPORT.md` was already untracked before this phase and was not changed by this work. No simulation engine, queueing formula, mathematical analysis, or existing test file was modified.

## Build and tests

Commands run from `D:\simultor`:

```text
dotnet build QueueSimulator.slnx --configuration Release --no-restore
dotnet test QueueSimulator.slnx --configuration Release --no-build --no-restore --verbosity minimal
```

- Release build: succeeded, 0 errors.
- Build warnings: 6 `NU1701` warnings. The legacy .NET Framework asset selection affects OpenTK 3.3.1, OpenTK.GLWpfControl 3.3.0, and SkiaSharp.Views.WPF 3.119.2 in the Desktop and Desktop.Tests projects.
- Desktop tests: 17 passed, 0 failed, 0 skipped.
- Core/Engine tests: 144 passed, 0 failed, 0 skipped.
- Total: 161 passed, 0 failed, 0 skipped. This is the current execution result; it is not inferred from historical documentation.

Restore had already completed for this checked-out solution as part of the development baseline. The Release build used `--no-restore` as shown above.

## UI smoke check

Launched the newly built executable at:

```text
D:\simultor\src\QueueSimulator.Desktop\bin\Release\net10.0-windows\QueueSimulator.Desktop.exe
```

Windows UI Automation confirmed the main window opened on Simulation Setup. Invoking each of the four navigation controls loaded the corresponding page: Simulation Setup, Simulation dashboard, Simulation results, and Simulation Analytics. The Cost Analysis and Goodness of Fit route labels were absent. UI Automation successfully resized the window from its initial dimensions. The app process remained responsive throughout the checks and was closed after verification.

The checks were performed at the current desktop scaling only. A manual customer simulation was not run during this shell-only smoke check; the automated solution tests passed. No screenshot artifact was captured.

## Git and review state

- Active branch: `ui-ux-redesign`.
- HEAD baseline commit: `af21d19379d186053030f1270b9294758919e25f`.
- Changes are left uncommitted for review.
- No remote repository was modified.

## Confirmation and next step

The work changes the application shell and navigation behavior requested for Phase 1.1. The simulation engine and mathematical formulas remain unchanged. Existing tests were not edited; two focused desktop navigation tests were added. Review the uncommitted diff and this report before authorizing the next UI/UX phase.
