# Phase 6B — Discrete Poisson Interarrival Implementation

**Project:** QueueSimulator (`D:\simultor`)
**Branch:** `ui-ux-redesign`
**Status:** Implemented for review; Phase 6B changes are uncommitted.

## Summary

Added a discrete Poisson interarrival sampler as a separate arrival option. The existing exponential sampler remains unchanged. Discrete Poisson arrivals are accepted in stochastic G/G/1 and G/G/C configurations with FCFS or preemptive-resume priority, and are rejected for service distributions and the M/M/1, M/G/1, M/M/C, and M/G/C model families.

The sampler applies the Poisson probability mass function through inverse cumulative sampling. It uses the recurrence

```text
p(0) = exp(-lambda)
p(k + 1) = p(k) * lambda / (k + 1)
```

and selects the first integer `k` whose cumulative probability is at least the uniform draw. This avoids factorial evaluation. Kahan compensated summation and a bounded support loop are used; the final support bound is `ceil(lambda + 16 * sqrt(lambda) + 128)`, after which the last support value is returned if accumulated floating-point probability still falls just short of the draw. Supported lambda is finite, greater than zero, and at most 700; the upper limit keeps `exp(-lambda)` representable in double precision. At extremely small positive lambda, double precision can round the zero-count probability to 1, so rare nonzero counts may not be distinguishable by the sampler’s finite precision.

## Parameter and time-unit semantics

`PoissonLambda` is the expected discrete count per step, not a continuous-time rate. The internal `PoissonTimeStep` is one selected-time-unit step by default. The sampler returns `k * PoissonTimeStep`.

For lambda `λ` and step length `Δ`, the configured-duration moments are:

```text
Mean interarrival duration     = λ * Δ
Variance                       = λ * Δ²
Equivalent long-run rate       = 1 / (λ * Δ)
```

At `Δ = 1`, these reduce to mean `λ`, variance `λ`, and rate `1/λ`. When Setup changes time units, it scales `PoissonTimeStep` and leaves `PoissonLambda` unchanged, preserving physical arrival intervals. Setup labels the option **Poisson (discrete interarrival)** and the input **Mean discrete interval count (λ)**. It retains the separate arrival label **Exponential (Poisson arrivals)** and the service label **Exponential**. No formula panel was added.

## Compatibility and theory

- Poisson is included in the arrival distribution choices only when G/G/1 or G/G/C is selected.
- Service choices retain the existing supported distributions; Poisson is never offered for service.
- Both FCFS and preemptive-resume priority remain selectable with G/G/1 and G/G/C.
- `SimulationConfiguration.GetStabilityInfo` uses the effective mean interarrival duration `λΔ`.
- `QueueingAnalysisService` sees the Poisson sampler’s effective mean and variance and processes it through the existing G/G approximations. It does not classify this distribution as exponential and does not use exact M/M/1, M/G/1, or M/M/C formula branches for it.
- Preemptive-priority formulas remain available only under the existing M/M/1 conditions. G/G priority analysis remains labeled unavailable for priority-specific steady-state metrics; the existing exact single-server empty-probability identity is retained.

## Zero intervals and event handling

Discrete Poisson samples may equal zero. The sampler does not resample or increase them. `DiscreteEventSimulationEngine.ScheduleNextArrival` now permits a zero sample to enqueue an arrival at the current timestamp, while still rejecting nonfinite or negative samples and positive intervals that fail to advance the floating-point clock. Existing event precedence processes departures before same-time arrivals, then orders same-type events by sequence number; the existing customer arrival sequence preserves FIFO order within an equal-priority class.

To prevent a pathological stream of same-time events from running indefinitely when a time horizon is the only stop condition, the engine throws a clear `InvalidOperationException` after 1,000,000 consecutive zero interarrival samples. Finite customer limits and the configured horizon retain their existing termination behavior. Service durations still must advance the clock and remain positive.

`StatisticsCollector` already records a genuine zero interarrival value. Results, the Arrival gaps chart, and customer CSV export retain those zero observations; the first-arrival convention remains unchanged (the first arrival has no preceding interval).

## Tests added or extended

- `DistributionSamplingTests`: inverse-CDF mappings including lambda 1.8 / draw 0.65 → 2 and lambda 2.8; moments and variance; empirical sample mean and variance; zero samples; invalid/extreme inputs including unrepresentable effective moments; seeded reproducibility; invalid random draws; factory registration.
- `ModelDisciplineDistributionMatrixTests`: extends the existing compatible model × discipline × distribution matrix with discrete Poisson arrivals and every existing general-service distribution; verifies deterministic replay, arrival-only/model restrictions, same-time FCFS ordering, zero-gap statistics, priority preemption/resumption, horizon termination, and rejection of positive intervals lost to floating-point precision.
- `QueueingAnalysisTests`: verifies effective Poisson arrival moments enter the Marchal G/G/1 approximation and that discrete Poisson priority is not assigned exact M/M/1 priority formulas.
- `SetupViewModelTests`: verifies the option is available only for supported general-arrival models, stays available with both disciplines, is absent from service choices, and preserves physical time scale through unit conversions.
- `CsvExportServiceTests`: verifies a zero interarrival is written as numeric zero in the customer CSV.

## Backup, history, and baseline

AntiGravity was confirmed finished before this work. The separate pre-edit copy is `D:\simultor_phase6b_preedit_20261208`.

Backup comparison found 5,923 files and 1,076 directories on both sides, totaling 13,673,517,350 bytes on each. No files were missing or extra; there were no size mismatches. SHA-256 matched for every copied file except `.git/index`, which changed after creating the requested checkpoint. The source contents and all other copied files matched. The backup was made before the Poisson implementation and is retained unchanged.

The fresh pre-edit Release test run passed **494/494 tests**. The earlier Phase 5.2 report recorded 493 passing and one failure because the `StableNonMarkovSingleServerPriorityProvidesOnlyExactEmptyProbability` test had its traffic-intensity and empty-probability expected values reversed. The Phase 5.3 source/test state corrected that assertion; the pre-edit unfiltered run confirmed the 494-test result.

A local checkpoint was created on `ui-ux-redesign` before the Poisson changes:

```text
158ecd257b47d155c972afa821d7686b73c7587d
Checkpoint: verified Phase 4B, 5.2, and 5.3 before Poisson arrivals
```

Existing history was preserved. Nothing was pushed. Phase 6B implementation changes remain outside that commit.

## Build and test results

Restore, build, and tests used the isolated artifacts path `D:\simultor_phase6b_build_20261208`.

- Restore: succeeded.
- Release build: succeeded, 0 errors, 6 NU1701 dependency compatibility warnings for existing WPF packages restored from .NET Framework targets.
- Complete unfiltered test suite: **545 passed, 0 failed, 0 skipped**.
  - `QueueSimulator.Tests`: 437 passed.
  - `QueueSimulator.Desktop.Tests`: 108 passed.

## Runtime verification and screenshots

The actual isolated Release WPF executable was launched. Windows UI Automation verified the selected G/G/1 and Poisson Setup controls, and the app was exercised with FCFS and preemptive-resume priority configurations. Captures are in `artifacts/phase6b/`:

- [Poisson Setup](artifacts/phase6b/Setup-Poisson.png)
- [FCFS Live Simulation](artifacts/phase6b/Live-Poisson-FCFS.png)
- [Preemptive-priority Live Simulation](artifacts/phase6b/Live-Poisson-PreemptivePriority.png)
- [FCFS Results snapshot](artifacts/phase6b/Results-Poisson-FCFS-Partial.png)
- [Priority Results](artifacts/phase6b/Results-Poisson-PreemptivePriority.png)
- [Arrival gaps Analytics](artifacts/phase6b/Analytics-Poisson-ArrivalGaps.png)
- [Prepared Live Simulation](artifacts/phase6b/Live-Poisson-Prepared.png)

Runtime observations:

- Setup rendered the distinct **Poisson (discrete interarrival)** option and its lambda input; Poisson was absent from service options.
- FCFS execution admitted simultaneous customers and recorded zero interarrival gaps. The Results customer table showed `0.0000`; Analytics displayed zero-valued observations on the Arrival gaps chart.
- The preemptive-priority run admitted eight customers at the same timestamp, completed all eight, and recorded a preemption and resumed service. Results showed the G/G/1 preemptive-resume discipline and customer-level zero gaps.
- The priority screenshot’s run reached the configured 1,000-minute observation horizon after the eight customers completed. The long FCFS runtime screenshot is a consistent in-progress snapshot; its Results and Analytics screenshots were captured later during that same finite-horizon run, so their snapshot times and arrival counts differ.

**Exact executable:** `D:\simultor_phase6b_build_20261208\bin\QueueSimulator.Desktop\release\QueueSimulator.Desktop.exe`

## Files changed in Phase 6B

Application source:

- `src/QueueSimulator.Core/Abstractions/IDistributionSampler.cs`
- `src/QueueSimulator.Core/Enums/DistributionType.cs`
- `src/QueueSimulator.Core/Models/DistributionConfiguration.cs`
- `src/QueueSimulator.Core/Models/SimulationConfiguration.cs`
- `src/QueueSimulator.Engine/Random/DistributionSamplerFactory.cs`
- `src/QueueSimulator.Engine/Random/PoissonInterarrivalSampler.cs` (new)
- `src/QueueSimulator.Engine/Simulation/DiscreteEventSimulationEngine.cs`
- `src/QueueSimulator.Desktop/ViewModels/DistributionEditorViewModel.cs`
- `src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs`
- `src/QueueSimulator.Desktop/Views/DistributionEditorView.xaml`

Tests:

- `tests/QueueSimulator.Tests/DistributionSamplingTests.cs`
- `tests/QueueSimulator.Tests/ModelDisciplineDistributionMatrixTests.cs`
- `tests/QueueSimulator.Tests/QueueingAnalysisTests.cs`
- `tests/QueueSimulator.Desktop.Tests/SetupViewModelTests.cs`
- `tests/QueueSimulator.Desktop.Tests/CsvExportServiceTests.cs` (new)

Deliverables:

- `PHASE_6B_POISSON_IMPLEMENTATION_REPORT.md` (this report)
- Seven runtime screenshots under `artifacts/phase6b/`

## Git status and limitations

Branch remains `ui-ux-redesign`. The Phase 6B source, tests, report, and screenshots are uncommitted for review. No push was performed.

The inverse-CDF implementation is bounded to lambda ≤ 700. Very small lambda values remain valid if positive and finite, though probabilities smaller than double-precision resolution may round away. A run with more than one million consecutive zero intervals ends with an explicit exception to protect horizon-only runs from nonprogress. Existing NU1701 dependency warnings remain.
