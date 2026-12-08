# Functional Capability Audit — Queueing Models, Distributions and Priority Scheduling

**Audit date:** 8 December 2026  
**Project:** `D:\simultor`  
**Branch:** `ui-ux-redesign`  
**Scope:** read-only source, tests and current executable/test evidence. No application or test source was edited for this audit.

## 1. Executive summary

The concern that selecting preemptive priority forces exponential service is **not true of the current source**. `SimulationSetupViewModel.UpdateModelRules()` now derives the available arrival and service distributions from the selected queue model, independent of discipline. Thus M/G/1 and M/G/C retain general-service choices under preemptive priority; G/G models retain general choices for both streams. `SimulationConfiguration.ValidateModelDistributionCompatibility()` agrees, and the event engine can preempt and resume service on one or multiple servers. A current setup regression test explicitly selects M/G/C + priority + Gamma service.

This is distinct from analytical theory. Exact steady-state preemptive-priority class results are supplied only for stochastic M/M/1. For other priority configurations, the analysis returns unavailable priority queue/wait/system measures instead of applying FCFS approximations. Non-preemptive priority is an enum and can be executed by the engine/priority queue, but it is not offered in the WPF scheduling selector, and the analytical service rejects it.

The existing tests give meaningful coverage of all six model distribution rules, single- and multi-server stochastic FCFS scenarios, general-service stochastic M/G/C priority, priority resumption/tie behavior, and theory limitations. I did not obtain a clean, freshly built solution-wide run in this environment: the open `QueueSimulator.Desktop` process (PID 24052) locked the Release WPF apphost and DLL. Engine tests built and passed 148/148; the existing, already-built Desktop test assembly passed 85/85. Those two figures are separate evidence, not a claim that the complete solution was freshly rebuilt and passed together.

## 2. Model capability matrix

“Concrete distributions” below means Exponential, Deterministic, Uniform, Normal, Gamma, Erlang, or Empirical. `General` is a model category, not a sampler. See `SimulationConfiguration.ValidateModelDistributionCompatibility()` and `SimulationSetupViewModel.UpdateModelRules()`.

| Model | UI arrival choices | UI service choices | Server count | Config validation in stochastic mode | UI scheduling choices | Engine and manual mode | Theory |
|---|---|---|---:|---|---|---|---|
| M/M/1 | Exponential | Exponential | exactly 1 | both exponential | FCFS, preemptive priority | stochastic and manual; manual times are supplied values | Exact FCFS M/M/1; exact preemptive priority class results for stochastic M/M/1 |
| M/G/1 | Exponential | any concrete distribution | exactly 1 | M arrivals + concrete service | FCFS, preemptive priority | stochastic and manual; priority resumption works with general service | Exact FCFS Pollaczek–Khinchine mean results; no implemented exact priority theory except exponential M/M/1 |
| G/G/1 | any concrete distribution | any concrete distribution | exactly 1 | both concrete | FCFS, preemptive priority | stochastic and manual | Marchal G/G/1 approximation (with noted exact special cases); no priority theory |
| M/M/C | Exponential | Exponential | any integer ≥1; C=1 is accepted | both exponential | FCFS, preemptive priority | stochastic and manual | Exact Erlang C; C=1 reduces to M/M/1 |
| M/G/C | Exponential | any concrete distribution | any integer ≥1 | M arrivals + concrete service | FCFS, preemptive priority | stochastic and manual; multi-server preemption/resumption is implemented | M/M/C baseline with service-variability adjustment; exact formulas for M/M/C special case |
| G/G/C | any concrete distribution | any concrete distribution | any integer ≥1 | both concrete | FCFS, preemptive priority | stochastic and manual | M/M/C baseline with arrival and service variability adjustment; exact M/M/C special case |

### What “supported” means here

- **Selectable:** model and discipline entries in `SimulationSetupViewModel.AvailableModels` and `.SchedulingOptions`; distribution choices are bound to each editor’s `AvailableDistributions`.
- **Validated:** `SimulationConfiguration.Validate()` checks server constraints, distribution validity and model/distribution compatibility. In manual mode the model/distribution compatibility block is skipped because the finite customer rows supply service and arrival times.
- **Executed:** `DiscreteEventSimulationEngine.Initialize()` validates, creates samplers, and executes stochastic arrivals or supplied manual arrivals. `HandleArrival()` and `PreemptServer()` implement the scheduling behavior.
- **Analyzed:** `QueueingAnalysisService.Analyze()` is separate from the simulator and marks unavailable theory explicitly. Simulation execution does not require a supported steady-state formula.

## 3. Scheduling discipline compatibility

| Discipline | WPF selector | Queue ordering | Preemption | Stochastic priorities | Analytical theory |
|---|---|---|---|---|---|
| FCFS | Yes | Arrival sequence/FIFO | No | No: `SamplePriority()` assigns 0 | Model-specific FCFS theory listed above |
| PreemptivePriority | Yes | Lower integer is higher priority; original arrival order/FIFO within a class | Yes; higher-priority arrival interrupts a lower-priority active customer, retaining remaining work | Yes, using configured probability weights | Exact class formulas only stochastic M/M/1; other queue/wait/population priority metrics unavailable |
| NonPreemptivePriority | **No** | Priority queue implementation supports it (`CustomerQueue` treats every discipline other than FCFS as priority ordered) | No: engine’s preemption branch is specifically `PreemptivePriority` | Engine sampling code assigns classes for any non-FCFS discipline | Explicitly rejected by `ValidateAnalyticalModelCompatibility()` |

The configuration validator does not reject `NonPreemptivePriority`, so it can be constructed programmatically and run, but it is not a user-selectable feature in the current Setup screen. No non-preemptive UI workflow or non-preemptive model-wide smoke test was found.

Priority weights are a dictionary from integer class to probability. `SimulationConfiguration.ValidateCore()` requires a nonempty dictionary, finite nonnegative values, at least one positive value, and sum 1 within `1e-12`. The Setup UI exposes three weights, for classes 1–3. The engine draws one priority when it schedules each stochastic arrival; default exactly equal 1/3 weights use `NextInt(1,4)` to preserve seeded behavior, otherwise it walks sorted classes with a cumulative weighted draw. Manual priorities come from the rows. Notably, configuration validation checks these weights even for FCFS, although FCFS itself does not use them.

## 4. Priority scheduling implementation and cause of the former restriction

Current source does not contain an M/M/1-only **simulation** restriction. The former-looking restriction was a mismatch between the then-current UI instruction/options and model capabilities; the present model rules no longer branch on priority when building allowed distribution lists. `SimulationSetupView.xaml` binds the two scheduling entries and model selection to the ViewModel, and distribution ComboBoxes bind to `AvailableDistributions`.

`HandleArrival()` samples one service requirement for a new customer, records the arrival and starts service if a server is idle. If all are busy and the discipline is `PreemptivePriority`, it asks `ServerPool.TryGetPreemptableServer()` for a lower-priority active customer; otherwise it enqueues the arrival. This path is distribution-agnostic.

`PreemptServer()` releases the active customer at the current time, calls `Customer.Preempt()` to preserve remaining service, records the preemption, removes that customer’s stale departure event, requeues it, then starts the incoming customer on the released server. When service later resumes, the engine schedules departure after `RemainingServiceTime`, not a newly sampled service requirement. Consequently, service is sampled once per customer.

On multiple servers, the victim is the active customer with the greatest numeric priority value below the incoming customer’s class (the lowest priority). Ties choose the most recently started service; remaining ties choose the lowest server ID. The waiting queue orders by numeric priority, then original arrival sequence, then enqueue sequence. Equal-priority arrivals do not preempt one another.

The preemptive-priority analysis restriction is mathematical/theoretical: `QueueingAnalysisService` only computes exact class formulas for stochastic M/M/1. For stable priority models outside M/M/1 it returns unavailable P0, wait probability, Wq, W, Lq, and L; the Setup preview labels the model simulation-capable and says exact steady-state priority formulas are M/M/1-only. M/G/C + priority + Gamma is expressly covered in a Setup VM test and an engine stochastic test.

## 5. Distribution audit

Every `DistributionType` enum value is listed. `DistributionSamplerFactory.Create()` supplies samplers for the seven concrete types; `General` is rejected.

| Distribution | Sampling law / implementation | Parameters and moments | Validation / notes |
|---|---|---|---|
| Exponential | Inverse transform: `X = -ln(U)/rate`, with U in (0,1) | rate λ (arrivals) or μ (service); mean `1/rate`, variance `1/rate²`. UI allows entering either mean or rate and converts reciprocally. | finite positive rate; sampled durations positive finite. |
| Deterministic | `X = mean` | positive mean; variance 0. | finite mean >0. |
| Uniform | `X = min + (max-min)U` | minimum, maximum; mean `(min+max)/2`, variance `(max-min)²/12`. | finite `0 ≤ min < max`; minimum 0 is accepted, but open-unit U means sampled values are above the lower endpoint in ordinary cases. |
| Normal (positive-truncated) | Draw standard Normal with Box–Muller, form `mean + sd·Z`, retry until finite and >0 (max 10,000 attempts) | input mean and standard deviation. Effective mean `m + s·φ(α)/(1-Φ(α))`; effective variance `s²[1 + αη − η²]`, where `α=−m/s`, `η=φ(α)/(1−Φ(α))`. | finite positive mean and SD. `Moments` computes truncated moments; this is not an untruncated normal law. Bounded retry may throw for extreme parameters. |
| Gamma | Marsaglia–Tsang gamma sampler; for shape `<1`, boost shape then multiply by `U^(1/shape)` | UI inputs mean and variance; shape=`mean²/variance`, scale=`variance/mean`. Core config also supports direct shape and scale fields, but Setup editor does not expose those direct fields. Moments shape·scale and shape·scale². | Positive finite parameters; moments must remain finite. For direct shape/scale, both must be positive. |
| Erlang | Gamma implementation with integer shape and scale `1/rate` | UI integer shape `k` and rate; mean `k/rate`, variance `k/rate²`. | `1 ≤ shape ≤ 1,000,000`, finite rate >0 and finite moments. |
| Empirical | Choose an observation uniformly by index (`NextInt(0,n)`) | UI accepts a flat list of observations; all values receive equal probability. Mean is arithmetic average; variance is population variance. | Nonempty, finite, strictly positive raw observations. No frequency weights, probability column, or user-configured cumulative lookup table. |
| General | No sampler | Model notation/category only | Factory rejects with `NotSupportedException`; UI filters it out. |

All concrete samplers can be used for arrivals/services where the model’s M/G/G compatibility rules permit them; the Setup editor uses the same allowed list for each stream based on the model. Model constraints: M/M requires both exponential; M/G requires exponential arrivals and general service; G/G accepts concrete distributions in both streams. `Empirical` can thus serve as either arrival or service input for compatible models.

The editor’s general time-unit conversion multiplies duration-like values (mean, SD, min/max and observations) by the time factor, variance by its square, and rate by the reciprocal factor. This preserves units for exponential/Erlang rates. Gamma shape/scale are not surfaced as editor fields; the mean/variance parametrization is converted consistently. Manual arrival/service values and the maximum horizon are converted in `OnSelectedTimeUnitChanged()`.

## 6. Configuration switching findings

- **FCFS ↔ priority:** changing discipline updates visibility and the model instruction, but does not change the selected model or distributions. The three probability weights remain in the ViewModel and are used when priority is active. Switching back leaves those values stored. Validation still checks their sum even under FCFS; if the hidden values were edited to an invalid total, FCFS preparation can remain invalid although FCFS does not consume weights.
- **M/M/1 → M/G/1:** arrival choices remain exponential; service choices expand to concrete distributions. Existing values are kept in the editor. Switching back to M/M/1 contracts the ComboBox list but does not coerce the currently selected service distribution. `Build()` validates the parameters, while configuration validation rejects the model mismatch; the user must select an exponential service distribution. This is surfaced as validation rather than a silent valid coercion, though the selected value may no longer appear in the narrowed dropdown.
- **M/G/1 → G/G/1:** the arrival list expands to concrete distributions; service remains concrete. The ViewModel does not silently alter current settings.
- **Single → multi-server:** server count changes from single-server model to multi-server model without a model substitution. Going to a single-server model coerces count to 1. For multi-server models, count is retained.
- **Stochastic ↔ manual:** the stochastic/manual toggle retains the distribution editor values and customer rows. Unless the user has manually touched the horizon, entering manual mode saves and disables the time-horizon limit; returning to stochastic restores that prior horizon choice. In manual mode, distributions are still built/validated by the ViewModel, but model/distribution compatibility is skipped in `SimulationConfiguration` when a manual dataset exists. Manual rows supply their own customer priority when preemptive scheduling is active.
- **Changing a distribution:** the editor retains separate parameter values; changing the selected type does not wipe the other fields. Empirical observations are text input; parsing is deferred until `Build()`.
- **Changing time units:** values are transformed, not just relabeled. Invalid exponential text remains marked invalid and the derived reciprocal display uses “unavailable”; ordinary valid mean/rate conversion remains reciprocal.

No automatic change from M/G/C to M/M/C occurs when priority is selected. There is no priority-specific service-distribution clamp in `UpdateModelRules()`.

## 7. Theory comparison and limitations

Let λ be arrival rate, μ=1/E[S], `ρ=λE[S]` for one server, and for C servers `a=λE[S]`, `ρ=a/C`. Let `Ca²=Var[A]/E[A]²` and `Cs²=Var[S]/E[S]²` from the configured samplers’ effective moments.

### Implemented stable FCFS formulas

- **M/M/1:** `P0=1−ρ`, `P(wait)=ρ`, `Wq=E[S]ρ/(1−ρ)`; then `W=Wq+E[S]`, `Lq=λWq`, `L=λW`.
- **M/G/1:** `P0=1−ρ`, `P(wait)=ρ`; `Wq=E[S]ρ(1+Cs²)/(2(1−ρ))` (Pollaczek–Khinchine). `W`, `Lq`, and `L` are derived by the same Little’s-law steps.
- **G/G/1:** deterministic interarrival and service with `E[S]<E[A]` gets the exact no-wait special case (`P0=1−ρ`, `P(wait)=0`, `Wq=0`). If arrivals are exponential, it reduces exactly to Pollaczek–Khinchine. Otherwise Marchal is used:

  `Lq = ρ²(1+Cs²)(Ca²+ρ²Cs²) / (2(1−ρ)(1+ρ²Cs²))`

  `Wq = Lq·E[A]`. `P0=1−ρ` is labeled exact for a stable work-conserving single-server system; arrival-based `P(wait)` is unavailable for non-Poisson arrivals. Wq/Lq are marked approximate.

- **M/M/C (Erlang C):** `P0 = [ Σ(n=0..C−1) a^n/n! + a^C/(C!(1−ρ)) ]⁻¹`; `P(wait)= [a^C/(C!(1−ρ))]P0`; `Wq=P(wait)·E[S]/(C(1−ρ))`. The implementation evaluates the sums in log space. `W`, `Lq`, and `L` follow from `W=Wq+E[S]`, `Lq=λWq`, and `L=λW`.
- **M/G/C:** starts with the M/M/C `Wq`, multiplies by `(1+Cs²)/2`. For non-exponential service, it marks Wq and derived queue/system means approximate, while P0 and P(wait) are unavailable because the M/M/C baseline probabilities are not M/G/C probabilities. Exponential service (`Cs²=1`) reduces exactly to M/M/C.
- **G/G/C:** starts with M/M/C `Wq`, multiplies by `(Ca²+Cs²)/2`. For non-M/M/C inputs it marks Wq and derived means approximate, and P0/P(wait) unavailable. Exponential arrival and service is reported as the exact M/M/C special case.

The one-server subclasses of C models are accepted and reduce through the corresponding single-server branches. Critical or overloaded systems return no finite stationary queue/wait/population metrics. Offered load and model rates are still reported. Finite manual datasets are explicitly not given stochastic steady-state theory.

### Priority theory

For stochastic M/M/1 preemptive-resume, classes are sorted from smallest integer (highest priority) upward. For class k with probability `p_k`, cumulative load through class k `R_k=ρΣ(i≤k)p_i`, and prior cumulative load `R_(k−1)`, the code calculates:

`W_k = E[S] / ((1−R_(k−1))(1−R_k))`; `Wq_k = W_k−E[S]`.

It reports class arrival rate, cumulative load, mean turnaround, mean waiting, and class Little’s-law `L_k=λ_kW_k`, `Lq_k=λ_kWq_k`. These class results are exact under the method’s stated assumptions: Poisson arrivals, identical exponential service across classes, independently assigned class weights, preemptive-resume and FIFO within each class. Aggregate M/M/1 values are also returned; the tests check weighted means against the aggregate result. Aggregate `P(wait)` is unavailable for priority because the class mean formulas do not directly provide that arrival probability.

For other preemptive-priority models, even stable ones, exact class theory is unavailable. The engine still runs them. This is the main example where “theory unavailable” must not be confused with “simulation unsupported.”

## 8. Tests and functional verification evidence

### Existing tests inspected

- `DistributionSamplingTests.AllSixQueueingModelsValidateTheirDistributionMatrix` verifies all six model families’ compatibility rules; it is validation coverage, not six execution runs.
- `SingleServerModelTests.StochasticMm1Mg1AndGg1RunsUseConfiguredDistributionsAndMatchFcfsOracle` executes 100-customer seeded FCFS runs for M/M/1, M/G/1, and G/G/1.
- `MultiServerStochasticTests.StochasticMultiServerModelsMatchIndependentFcfsOracleAndRepeatBySeed` executes reproducible M/M/C, M/G/C, and G/G/C FCFS configurations (250 arrivals each) and checks conservation, oracle values, server utilization and non-overlapping Gantt segments.
- `PreemptivePriorityTests.StochasticMgCWithGeneralServiceAndPriorityRunsReproduciblyAndRecordsPreemptions` runs M/G/C with uniform service and priority, 100 arrivals, fixed seed, checks 100 completions, repeatability, class outputs, and preemption.
- Additional priority tests verify single-server stochastic classes, manual preemption, multiple interruptions/resumption, same-class FIFO, equal-priority equivalence with FCFS, multi-server victim selection and deterministic server-ID tie-breaking, and priority reference Gantt/metrics.
- `QueueingAnalysisTests` checks Marchal values, Erlang C and PK values, weighted M/M/1 priority means, unstable states, and unavailability of multi-server priority theory.
- `SetupViewModelTests` checks that M/G/C with preemptive priority includes Gamma in the service choices, can build a valid three-server configuration, and displays the priority-theory limitation.

### Test commands and results in this audit

1. `dotnet test QueueSimulator.slnx --configuration Release --verbosity normal` — engine test project completed **148 passed, 0 failed**. The full solution command failed in the Desktop project because `QueueSimulator.Desktop.exe` was held open by process PID 24052; MSBuild reported MSB3027/MSB3021 after retrying copy. The command emitted 25 repeated package compatibility warnings (NU1701) before failure.
2. `dotnet test tests/QueueSimulator.Desktop.Tests/QueueSimulator.Desktop.Tests.csproj --configuration Release --no-build --no-restore --verbosity minimal` — the existing Desktop test assembly reported **85 passed, 0 failed, 0 skipped**. This avoids the locked application output but does not establish that the assembly was freshly rebuilt from every current Desktop source change.
3. `dotnet test QueueSimulator.slnx --configuration Release --no-restore --verbosity minimal -p:UseAppHost=false` — engine project again **148 passed**; Desktop compilation still failed copying `QueueSimulator.Desktop.dll` because the same running process held it open. No full solution build/test pass is claimed.

Warnings identify OpenTK, OpenTK.GLWpfControl and SkiaSharp WPF assets restored from .NET Framework target assets for `net10.0-windows`. No dependency changes were made.

### Smoke coverage and gaps

The existing automated runs provide reproducible seeded execution evidence for all six models under FCFS, and for priority under single-server M/M/1 and multi-server M/G/C with general service. Tests also include overloaded finite multi-server runs and verify finite-run outputs. This audit did not create an ad hoc standalone run matrix for every combination of six models × FCFS/preemptive priority; in particular, G/G priority execution and all overloaded priority variants are not independently smoke-run here. Priority behavior is model-generic in `HandleArrival()`/`PreemptServer()`, but those combinations remain source-supported rather than individually tested evidence.

The user-visible WPF setup screen was not launched or interacted with during this audit. Its current choices were verified from XAML bindings and ViewModel source, and the M/G/C + priority + Gamma setup behavior is covered by `SetupViewModelTests`.

## 9. Confirmed issues, limitations and recommendations

### Confirmed design limitations

1. Non-preemptive priority is absent from the WPF selector despite the enum and engine queue behavior. Its analytical theory is not implemented. This may be intentional; UI should not imply availability until a complete workflow is decided.
2. Exact priority steady-state analysis is only available for stochastic M/M/1. General-service or multi-server priority still simulates and reports observed priority statistics, but Setup theory values for priority-specific waiting/queue measures remain unavailable.
3. Empirical inputs are equal-weight observations only; no user-supplied frequencies/probabilities are supported.

### UX/validation observations worth review

1. Narrowing model distribution options does not coerce a no-longer-compatible current selection. Core validation prevents preparing a mismatched stochastic configuration, so this is not silent model execution, but a stale selected value can remain after switching models and may appear blank in the narrowed ComboBox.
2. Priority probability validation is unconditional in `SimulationConfiguration.ValidateCore()`. Because Setup retains weights when switching to FCFS, invalid hidden weights can block FCFS configuration even though FCFS ignores them. Consider validating/normalizing weights only for priority disciplines or preserving a valid hidden set.
3. Non-preemptive priority is accepted by configuration but inaccessible in UI and rejected by analysis. Decide whether to expose it, implement theory, or label it as engine-only; do not present unavailable analytical output as a supported formula.

### Recommended work, ranked and estimated

| Priority | Recommendation | Effort |
|---|---|---|
| High | Close the switching/validation UX gap: ensure unsupported retained distributions are visibly reset or explicitly flagged; make FCFS validity independent of unused priority weights. Add focused regression tests. | Small (0.5–1.5 days) |
| High | Add deterministic seeded priority tests for G/G/1, G/G/C and M/M/C, including conservation, residual service, finite utilization, and overloaded finite runs. Keep theory unavailable unless a justified formula is implemented. | Small–medium (1–3 days) |
| Medium | Make discipline availability explicit: either expose non-preemptive priority with simulation and limitations clearly described, or remove the implication that it is a user feature. | Small for UI decision; medium if full test/docs path (1–3 days) |
| Medium | Consider empirical weighted samples only if the course/project requires frequency tables; validate positive finite weights and sample via cumulative weights. | Medium (2–4 days) |
| Medium | Document priority assumptions and theory scope in Setup/Results and course report. Preserve the distinction between observed finite-run statistics and steady-state reference values. | Small (0.5–1 day) |

For a fourth-semester Simulation and Modeling project, the current six model families, sampler moment tests, Erlang-C reference, reproducible priority engine, and explicit exact/approximate/unavailable theory states are already a sound scope. The most useful next step is focused correctness/UX coverage and a reproducible model/discipline demonstration table; adding new priority theory or multiple new samplers is less important than ensuring assumptions and limitations are presented accurately.

## 10. Source and test reference index

- Model validation, server constraints, stability, normal effective mean: [SimulationConfiguration.cs](src/QueueSimulator.Core/Models/SimulationConfiguration.cs#L57), especially `ValidateCore()`, `ValidateModelDistributionCompatibility()`, `GetStabilityInfo()`.
- Distribution fields and rules: [DistributionConfiguration.cs](src/QueueSimulator.Core/Models/DistributionConfiguration.cs#L54), `Validate()`.
- UI options and switching: [SimulationSetupViewModel.cs](src/QueueSimulator.Desktop/ViewModels/SimulationSetupViewModel.cs#L17), `OnSelectedModelTypeChanged()`, `OnSelectedDisciplineChanged()`, `OnSelectedTimeUnitChanged()`, `BuildConfiguration()`, `UpdateModelRules()`.
- Setup bindings: [SimulationSetupView.xaml](src/QueueSimulator.Desktop/Views/SimulationSetupView.xaml#L33); distribution ComboBox binding: [DistributionEditorView.xaml](src/QueueSimulator.Desktop/Views/DistributionEditorView.xaml#L9).
- Exponential input, validation, time conversion and editor build: [DistributionEditorViewModel.cs](src/QueueSimulator.Desktop/ViewModels/DistributionEditorViewModel.cs#L30), methods `SetAllowed()`, `Build()`, `ConvertUnits()`.
- Samplers: `src/QueueSimulator.Engine/Random/ExponentialSampler.cs`, `DeterministicSampler.cs`, `UniformSampler.cs`, `NormalSampler.cs`, `GammaSampler.cs`, `ErlangSampler.cs`, `EmpiricalSampler.cs`; factory is `DistributionSamplerFactory.Create()`.
- Event and priority logic: [DiscreteEventSimulationEngine.cs](src/QueueSimulator.Engine/Simulation/DiscreteEventSimulationEngine.cs#L220), methods `HandleArrival()`, `PreemptServer()`, `SamplePriority()`; [ServerPool.cs](src/QueueSimulator.Engine/Simulation/ServerPool.cs#L37), `TryGetPreemptableServer()`; [CustomerQueue.cs](src/QueueSimulator.Engine/Simulation/CustomerQueue.cs#L60), `Enqueue()`.
- Theory: [QueueingAnalysisService.cs](src/QueueSimulator.Engine/Analysis/QueueingAnalysisService.cs#L11), methods `Analyze()`, `ValidateAnalyticalModelCompatibility()`, `CalculateStable()`, `ErlangC()`, `AnalyzePriorityClasses()`.
- Existing focused tests: `tests/QueueSimulator.Tests/DistributionSamplingTests.cs`, `SingleServerModelTests.cs`, `MultiServerStochasticTests.cs`, `PreemptivePriorityTests.cs`, `QueueingAnalysisTests.cs`; Setup tests: `tests/QueueSimulator.Desktop.Tests/SetupViewModelTests.cs`.

## 11. Git state and preservation

The active branch remains `ui-ux-redesign`. The repository contains uncommitted Phase 4, setup/priority, Gantt, and Analytics-related work. `AnalyticsViewModel.cs` became modified and `AnalyticsChartsPhase51Tests.cs` became untracked while this audit was in progress; they were absent from the initial status snapshot and were not inspected or modified for this audit. All worktree content was preserved; nothing was staged, committed, reverted, or pushed.

Final observed status includes modified Core, Engine, Desktop and test sources; untracked `FUNCTIONAL_CAPABILITY_AUDIT.md`, `PHASE_4_IMPLEMENTATION_REPORT.md`, `artifacts/phase4/`, `AnalyticsChartsPhase51Tests.cs`, `GanttChartControlTests.cs`, and `ResultsViewModelTests.cs`. The audit report is the only intentional file created in this task; build/test commands refreshed ignored `bin`/`obj` output. No Phase 5 implementation was undertaken by this audit.
