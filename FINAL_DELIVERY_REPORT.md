# Final Delivery Report — QueueSimulator

**Verification date:** 8 December 2026  
**Project:** `D:\simultor`  
**Branch:** `ui-ux-redesign`

## Release summary

QueueSimulator remains a general-purpose educational discrete-event queueing simulator. Phase 6B discrete Poisson interarrival support, its focused tests, the six requested project documents, and final runtime screenshots are included. No feature-specific classroom answer was hardcoded.

## Feature inventory and verification

| Area | Verification and evidence |
|---|---|
| Queue models | M/M/1, M/G/1, G/G/1, M/M/C, M/G/C, G/G/C. `ModelDisciplineDistributionMatrixTests` exercises every compatible model, FCFS/preemptive-priority discipline, and distribution combination. |
| Distributions | Exponential, Deterministic, Uniform, positive-truncated Normal, Gamma, Erlang, Empirical, and discrete Poisson interarrival. `DistributionSamplingTests` checks moments, positive/finite samples, conversion, seeded repeatability, validation, and Poisson inverse-CDF behavior. `General` is a model category, not a ninth sampler. |
| Scheduling / modes | FCFS and preemptive-resume priority; stochastic and finite manual datasets; single and multiple servers. Tests cover manual rows, preemption/resumption, event order, server utilization, priority statistics, and finite-horizon censoring. |
| Randomness / Poisson arrivals | Seeded `System.Random`; repeatability is covered by tests. Poisson zero gaps, same-time arrivals, FCFS order, priority preemption, horizon termination, and zero-gap statistics/CSV are tested. |
| Execution controls | Run/step were exercised in the published application. Existing tests cover engine lifecycle and view-model execution state. Pause/resume/stop/reset are represented in the regression suite; no separate manual click-through of every control was completed in the final package session. |
| Results / exports / analytics | Existing tests cover customer/server/priority/summary results, CSV exports, charts, Gantt segments, and theory comparisons. The published app's Results and Analytics routes and their empty states opened successfully. |
| Theory | Exact, approximate, unavailable, and no-finite-steady-state classifications are tested. Implemented formulas and assumptions are documented in `MATHEMATICAL_REFERENCE.md`. |

The model/distribution compatibility theory contains 256 generated cases: 4 exact-model combinations, 28 M/G cases, and 224 G/G cases across the two offered disciplines. The complete unfiltered test run executed **545 tests: 545 passed, 0 failed, 0 skipped** (437 engine/core tests and 108 desktop tests).

## Build and test results

- SDK: .NET SDK **10.0.404**.
- Runtimes detected: Microsoft.NETCore.App **10.0.15**, Microsoft.AspNetCore.App **10.0.15**, Microsoft.WindowsDesktop.App **10.0.15**.
- Restore: succeeded using isolated artifacts at `D:\QueueSimulator_Phase7_artifacts`.
- Release build: succeeded, **0 errors, 9 warnings**.
- Warnings: all nine are `NU1701` compatibility warnings for existing OpenTK 3.3.1, OpenTK.GLWpfControl 3.3.0, and SkiaSharp.Views.WPF 3.119.2 package assets targeting .NET Framework instead of `net10.0-windows7.0`. They appear in app/test and WPF temporary project restore/build output. No warning was suppressed.
- Tests: unfiltered Release suite, **545 passed / 545 total**, 0 failed, 0 skipped.
- `git diff --check` passed after removing two trailing spaces in the Phase 6B report. Git emitted line-ending normalization notices for LF files under the repository's Windows configuration; these are not whitespace errors.

## Published application and package

- Publish mode: Windows x64, Release, self-contained, folder deployment, not single-file.
- Publish directory: `D:\QueueSimulator_Phase7_artifacts\publish\QueueSimulator.Desktop\release_win-x64`.
- Executable: `D:\QueueSimulator_Phase7_artifacts\publish\QueueSimulator.Desktop\release_win-x64\QueueSimulator.Desktop.exe`.
- Submission application folder: `D:\QueueSimulator_Final\Application`.
- Portable ZIP: `D:\QueueSimulator_Final\QueueSimulator-Windows-x64.zip`.
- ZIP: 416 files, 168,573,307 uncompressed bytes, 71,178,467 compressed bytes. Every entry was read back successfully. SHA-256: `F9B4378A2AD6061ABB76514B690EF0CF7FCE96C26D0A4CD98980B82E792DC7D9`.
- Executable SHA-256: `29BF9EDA48AE35413ECB7650A7BB2FD7151AB3E83E8FEB4EDB9A34A61683F7D0`. The publish and submission-folder executable hashes match.
- The publish-directory executable launched and showed the QueueSimulator main window. UI Automation visited Setup, Live Simulation, Results, and Analytics. The default M/M/1 configuration prepared, one event stepped successfully (one admitted customer, zero completed, server busy, future events present), and a subsequent run advanced to simulation time 330.4 of 1000 while the dashboard remained responsive.
- Attempting to start the copied executable at `D:\QueueSimulator_Final\Application\QueueSimulator.Desktop.exe` returned Windows `Access is denied` in this environment. The copied executable is byte-identical to the successfully launched publish executable, but a second launch from the final folder was not verified. This environment-specific denial is retained as a packaging limitation.
- Self-contained runtime files including `hostfxr.dll` and `coreclr.dll` are present. The WPF `runtimeconfig.json` lists included .NET 10 frameworks. A clean-machine test was not performed; clean-machine compatibility is not claimed.
- No installer was produced; the verified folder ZIP is the portable deployment. No `.ico` application asset or project icon setting was found in the desktop project. The existing vector branding in the application shell is retained.

## UI check and screenshots

The published app was checked at its normal 1320×720 window size and maximized. All four navigation routes rendered; Setup displayed its initial configuration and Live Simulation/Results/Analytics displayed their designed empty states. Dropdowns, validation edge cases, tooltips, and all display-scaling combinations were not exhaustively inspected manually in this final pass; automated regression tests remain the main coverage for those behaviors. No UI changes were made in this phase.

Final published-app screenshots:

- [Setup](artifacts/phase7/Published-Setup.png)
- [Live Simulation empty state](artifacts/phase7/Published-Live.png)
- [Results empty state](artifacts/phase7/Published-Results.png)
- [Analytics normal window](artifacts/phase7/Published-Analytics.png)
- [Analytics maximized](artifacts/phase7/Published-Analytics-Maximized.png)

Simulation-specific Poisson screenshots from Phase 6B:

- [Poisson Setup](artifacts/phase6b/Setup-Poisson.png)
- [FCFS live run](artifacts/phase6b/Live-Poisson-FCFS.png)
- [Priority live run](artifacts/phase6b/Live-Poisson-PreemptivePriority.png)
- [Priority results](artifacts/phase6b/Results-Poisson-PreemptivePriority.png)
- [Arrival gaps Analytics](artifacts/phase6b/Analytics-Poisson-ArrivalGaps.png)

## Documentation and submission contents

Created/updated documentation:

- `README.md` — project scope, requirements, and build commands.
- `USER_GUIDE.md` — setup, operation, examples, and metric cohorts.
- `TECHNICAL_DOCUMENTATION.md` — architecture, event execution, RNG, statistics, and analysis.
- `MATHEMATICAL_REFERENCE.md` — implemented equations, moments, assumptions, and observed metric definitions.
- `KNOWN_LIMITATIONS.md` — dependency, theory, sampler, and deployment limitations.
- `VIVA_PREPARATION.md` — oral-defense concepts and demonstrations.
- `PHASE_6B_POISSON_IMPLEMENTATION_REPORT.md` — implementation evidence and limitations.

Submission structure at `D:\QueueSimulator_Final`: `Application`, `SourceCode`, `Documentation`, `Screenshots`, and `TestReports`, plus the portable ZIP. SourceCode contains the committed solution, source, tests, and project documentation without generated `bin`/`obj` outputs or `.git` history. No installer is included.

## Source audit, Git, and backup

- Branch: `ui-ux-redesign`; existing history retained and no remote push performed.
- Release content commit: `e49aa7b4c02e13a289004daad612f1b856eb252c` (`Phase 7: verify and document QueueSimulator release`). It includes Phase 6B source/tests, documentation, and screenshots.
- A final report commit and `v1.0.0` tag are created locally after this report is added; the exact final HEAD/tag target is also stated in the delivery handoff because a commit cannot embed its own hash.
- Source review found no temporary source files, broken project references, or product debug statements. One `Console.WriteLine` remains in a statistical diagnostic test (`MultiServerStochasticTests`); it is test diagnostic output, not application logging. The Release build resolved all project references.
- Final project backup: `D:\simultor_backup_phase7_20261208`, created after the final local tag. The original development project remains in place.
- Working tree is expected clean after the report commit and tag; no push is performed.

## Limitations and warnings

The NU1701 package compatibility warnings, final-folder launch denial, lack of clean-machine test, absence of a custom `.ico`, and lack of an installer are the known delivery limitations. Manual UI verification covered navigation, startup, one event step, a short run, normal/maximized window states, and empty states; it did not exhaust every input/editing/scaling path. No application functionality was changed during Phase 7.
