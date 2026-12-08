# Phase 4B — Functional Corrections and Capability Verification

**Date:** 8 December 2026  
**Branch:** `ui-ux-redesign`  
**Scope:** distribution/model correction, FCFS/manual validation semantics, model and discipline execution coverage, theory classification, and runtime Setup checks.

## Summary

The phase addressed three Setup/configuration inconsistencies and one server-statistics defect revealed by broad priority coverage:

1. Changing to a model that disallows the selected distribution now visibly selects a compatible distribution and explains the adjustment. The editor’s other parameters are retained.
2. FCFS no longer fails validation because of hidden, unused priority weights. In manual mode, unused stochastic distribution parameters and priority probabilities are not validated or used to initialize random samplers.
3. Manual finite-run analysis now reports steady-state measures as unavailable instead of deriving them from irrelevant stochastic distribution settings.
4. Per-server completion counts now count the server on which completion occurred. Previously they inferred completions from Gantt segments, which double-counted a customer who was preempted on one server and completed on another.

The existing sampling laws, queueing formulas, event scheduling policy, and priority resumption semantics were not replaced. Formula classification continues to distinguish exact special cases by distribution type; a non-exponential distribution whose SCV happens to equal one is not mislabeled as an exact M/M/C case.

## Changes

| File | Change |
|---|---|
| `src/QueueSimulator.Core/Models/SimulationConfiguration.cs` | Scope priority-weight validation to stochastic priority configurations; skip unused stochastic distribution compatibility checks for manual datasets while retaining manual-row validation. |
| `src/QueueSimulator.Desktop/ViewModels/DistributionEditorViewModel.cs` | `SetAllowed` corrects a stale distribution selection to a permitted choice; `Build(validate: false)` supports unused manual-mode editor values without parsing or rejecting them. |
| `src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs` | `UpdateModelRules()` applies model-specific distribution choices, preserves other editor values, and displays a specific explanation when it changes a selection. Manual setup avoids validating unused stochastic editors. |
| `src/QueueSimulator.Engine/Simulation/DiscreteEventSimulationEngine.cs` | Manual runs no longer instantiate stochastic samplers. Stochastic runs retain the same sampler initialization and behavior. |
| `src/QueueSimulator.Engine/Analysis/QueueingAnalysisService.cs` | Manual datasets return explicit unavailable steady-state analysis. Exact/approximate classification remains distribution-aware. |
| `src/QueueSimulator.Engine/Simulation/StatisticsCollector.cs` | Track completion counts by the actual finishing server to avoid counting each server touched by a preempted customer as a completion. |
| `tests/QueueSimulator.Tests/QueueingAnalysisTests.cs` | Cover unavailable manual theory and non-exponential SCV=1 approximate classification. |
| `tests/QueueSimulator.Tests/ModelDisciplineDistributionMatrixTests.cs` | New parameterized seeded execution matrix plus controlled manual preemption/resumption and finite overloaded-run cases. |
| `tests/QueueSimulator.Desktop.Tests/SetupValidationRegressionTests.cs` | New Setup regressions for model correction, parameter retention, FCFS priority-weight handling, manual-mode irrelevant fields, and unit conversion. |

No Analytics or Gantt implementation files were changed in this phase. Existing unrelated working-tree changes were preserved; no commit or push was made.

## Verification

### Distribution and discipline matrix

`ModelDisciplineDistributionMatrixTests` exercised every model-compatible combination of the seven concrete distributions and both Setup disciplines (FCFS and preemptive-resume priority): **228 seeded configurations**. The test suite also includes controlled manual preemption/resume cases across one- and multi-server model configurations, plus overloaded finite M/M/1 cases. It verifies completion conservation, finite/nonnegative measures, service-time reconciliation, per-server completion and utilization consistency, non-overlapping Gantt intervals, priority outputs, and deterministic repeatability by seed.

Focused command result:

```text
234 passed, 0 failed, 0 skipped
```

The matrix initially exposed a server completion accounting error; the corrected counter is tested by the matrix.

### Restore, build and complete tests

Commands used an isolated artifacts directory to avoid a pre-existing application process locking the normal Release output:

```text
dotnet restore QueueSimulator.slnx --artifacts-path D:\simultor_phase4b_build
dotnet build QueueSimulator.slnx --configuration Release --no-restore --artifacts-path D:\simultor_phase4b_build
dotnet test QueueSimulator.slnx --configuration Release --no-restore --artifacts-path D:\simultor_phase4b_build --verbosity minimal
```

| Step | Result |
|---|---|
| Restore | Succeeded |
| Release build | Succeeded, 0 errors, 9 NU1701 compatibility warnings |
| Engine tests | 383 passed, 0 failed, 0 skipped |
| Desktop tests | 97 passed, 0 failed, 0 skipped |
| Total | **480 passed, 0 failed, 0 skipped** |

The warnings concern OpenTK, OpenTK.GLWpfControl, and SkiaSharp WPF assets restored from .NET Framework target assets for `net10.0-windows`; dependencies were not changed.

### Runtime executable and Setup checks

Fresh Release executable:

```text
D:\simultor_phase4b_build\bin\QueueSimulator.Desktop\release\QueueSimulator.Desktop.exe
```

This isolated executable launched and its Setup screen was inspected using Windows UI Automation. Runtime selection checks confirmed:

- M/G/C + preemptive priority + Gamma service is selectable and reports a valid configuration; priority theory is correctly disclosed as M/M/1-only.
- M/G/1 + preemptive priority + Uniform service is selectable.
- G/G/1 accepts general arrival and service distributions with priority.
- G/G/C accepts general service with priority.
- Switching from a general-service model to M/M/1 changes the service selection to Exponential and presents an explanatory notice while preserving other editor parameters.
- M/M/1 with preemptive priority remains available.

Captured screenshots from the fresh executable are in [`artifacts/phase4b`](artifacts/phase4b/):

- [`MM1-Priority.png`](artifacts/phase4b/MM1-Priority.png)
- [`MG1-Priority-Uniform.png`](artifacts/phase4b/MG1-Priority-Uniform.png)
- [`MGC-Priority-Gamma.png`](artifacts/phase4b/MGC-Priority-Gamma.png)
- [`GG1-General-Priority.png`](artifacts/phase4b/GG1-General-Priority.png)
- [`GGC-Priority-General.png`](artifacts/phase4b/GGC-Priority-General.png)
- [`ModelSwitch-MM1.png`](artifacts/phase4b/ModelSwitch-MM1.png)

The earlier screenshot attempt left a dropdown open in `Switch-MM-C-Exponential.png`; the clean model-switch capture is `ModelSwitch-MM1.png`.

The automated engine matrix provides execution coverage; the UI checks verify Setup choices and configuration validation. A full interactive WPF run for each of the 228 combinations was not performed.

## Confirmed capability and theory scope

- Priority simulation remains distinct from priority theory. The engine supports preemptive-resume with general service and multiple servers; exact steady-state priority class analysis remains limited to stochastic M/M/1.
- The WPF selector offers FCFS and preemptive priority. Non-preemptive priority remains outside this phase.
- M/M/C exact special-case labels depend on exponential distributions, not merely matching first two moments. General-arrival/service models remain approximate or unavailable where specified by the analysis service.
- Manual finite datasets have no stationary stochastic theory result; their steady-state analysis is unavailable.
- Empirical sampling remains uniform over raw observations. Weighted frequency input was not added.

## Backup and preservation

A pre-edit backup was created at `D:\simultor_phase4b_backup_20261208`; the prior `D:\simultor_backup` was preserved. The backup contained 6,191 files, 1,267 directories, and 13,665,231,020 bytes. The copy was compared against the source; all copied paths matched after a final sync, and SHA-256 checks matched on the inspected pre-edit source/test files. This is a recoverable full project copy.

All edits remain uncommitted on `ui-ux-redesign`. No remote was used. The changes listed above are the phase’s intended source/test changes; screenshots and this report are new artifacts. Existing unrelated Phase 4 and Analytics/Gantt work was retained.

## Limitations

- Runtime UI checks covered representative model and discipline selections, not every distribution × model combination; the automated seeded matrix covers the compatible stochastic combinations.
- Existing NU1701 package compatibility warnings remain.
- No changes were made to non-preemptive priority availability, weighted empirical observations, or analytical theory beyond correctly labeling manual/unsupported results.
