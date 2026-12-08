# Targeted Technical Verification Report

Audit date: 2026-12-08. Findings below are based on inspected source and checked-in tests unless explicitly marked historical or unverified. No application source was modified.

## 1. Queueing theory formulas

Primary implementation: `src/QueueSimulator.Engine/Analysis/QueueingAnalysisService.cs`, `CalculateStable`, `ErlangC`, `AnalyzePriorityClasses`, `Compare`. Common notation: `a=E[S]/E[A]=λE[S]` is offered load; `C` servers; `ρ=a/C`; `Ca²=Var(A)/E[A]²`; `Cs²=Var(S)/E[S]²`; `Wq` is mean queue wait; `W=Wq+E[S]`; `Lq=λWq`; `L=λW`. All finite steady-state delay formulas require stability (`a<C`).

The relevant implementation branch, reproduced from `CalculateStable`:

```csharp
if (config.ModelType is QueueingModelType.MM1 or QueueingModelType.MMC)
{
    if (c == 1)
    {
        double p0 = 1 - rho;
        double wq = meanS * rho / (1 - rho);
        return ("Exact M/M/1 birth-death steady state", QueueingAnalysisMetric.Exact(p0),
            config.Discipline == SchedulingDiscipline.PreemptivePriority
                ? QueueingAnalysisMetric.Unavailable("The aggregate probability of any initial wait is not given by the priority mean-value formulas.")
                : QueueingAnalysisMetric.Exact(rho), QueueingAnalysisMetric.Exact(wq));
    }

    (QueueingAnalysisMetric p0m, QueueingAnalysisMetric pwm) = ErlangC(rho, c);
    QueueingAnalysisMetric wait = Derive(pwm, value => value * meanS / (c * (1 - rho)));
    return ("Exact M/M/C Erlang-C steady state", p0m, pwm, wait);
}

if ((config.ModelType is QueueingModelType.MG1 or QueueingModelType.MGC) && c == 1)
{
    double wq = meanS * rho * (1 + cs2) / (2 * (1 - rho));
    return ("Exact Pollaczek–Khinchine M/G/1 mean-value formulas", QueueingAnalysisMetric.Exact(1 - rho),
        QueueingAnalysisMetric.Exact(rho), QueueingAnalysisMetric.Exact(wq));
}

if (config.ModelType == QueueingModelType.MG1)
{
    double wq = meanS * rho * (1 + cs2) / (2 * (1 - rho));
    return ("Exact Pollaczek–Khinchine M/G/1 mean-value formulas", QueueingAnalysisMetric.Exact(1 - rho),
        QueueingAnalysisMetric.Exact(rho), QueueingAnalysisMetric.Exact(wq));
}

if (config.ModelType == QueueingModelType.GG1 || (config.ModelType == QueueingModelType.GGC && c == 1))
{
    if (config.ArrivalDistribution.DistributionType == DistributionType.Deterministic &&
        config.ServiceDistribution.DistributionType == DistributionType.Deterministic && meanS < a.Mean)
        return ("Exact deterministic no-wait single-server case", Exact(1-rho), Exact(0), Exact(0));

    if (arrivalsPoisson)
    {
        double wq = meanS * rho * (1 + cs2) / (2 * (1 - rho));
        return ("Pollaczek–Khinchine exact Poisson-arrival reduction", Exact(1-rho), Exact(rho), Exact(wq));
    }

    double rho2 = rho * rho;
    double denominator = 2 * (1 - rho) * (1 + rho2 * cs2);
    double lqMarchal = rho2 * (1 + cs2) * (ca2 + rho2 * cs2) / denominator;
    double wqMarchal = lqMarchal * a.Mean;
    return ("Marchal G/G/1 approximation", Exact(1-rho),
        Unavailable("Arrival-based waiting probability is not determined by rho for non-Poisson arrivals."),
        Approximate(wqMarchal));
}

(QueueingAnalysisMetric baselineP0, QueueingAnalysisMetric baselinePw) = ErlangC(rho, c);
QueueingAnalysisMetric baselineWqMetric = Derive(baselinePw, value => value * meanS / (c * (1 - rho)));
if (config.ModelType == QueueingModelType.MGC)
{
    QueueingAnalysisMetric adjusted = Derive(baselineWqMetric, value => value * (1 + cs2) / 2);
    // Exponential service retains exact M/M/C special case; otherwise P0/Pw unavailable.
}
QueueingAnalysisMetric ggAdjusted = Derive(baselineWqMetric, value => value * (ca2 + cs2) / 2);
```

Confirmed: non-Poisson G/G/1 implements the supplied Marchal equation exactly for `Lq`; it derives `Wq=Lq·E[A]` and then `Lq=λWq` through `Analyze` (λ=1/E[A]). The special deterministic no-wait case and exponential-arrival reduction run before Marchal.

For multi-server general models, the implemented base is `Wq(M/M/C)=ErlangCProbabilityOfWait·E[S]/(C(1−ρ))`. M/G/C multiplies this by `(1+Cs²)/2`; G/G/C multiplies by `(Ca²+Cs²)/2`, confirming the stated equation. The app returns adjusted waiting and derived `W`, `Lq`, `L`, but for genuinely general M/G/C and G/G/C it does not misrepresent Erlang-C baseline `P0` or wait probability as that model’s probabilities; these are unavailable. Exponential special cases preserve exact M/M/C values.

M/M/1: `P0=1−ρ`, `P(wait)=ρ`, `Wq=E[S]ρ/(1−ρ)`. M/G/1: Pollaczek–Khinchine `Wq=E[S]ρ(1+Cs²)/(2(1−ρ))`, `P0=1−ρ`, `P(wait)=ρ`. Exact M/M/C uses Erlang-C `P0` and `P(wait)` and the wait formula above. For G/G/1 Marchal, P0=`1−ρ` is marked exact, while arrival wait probability is unavailable for non-Poisson arrivals.

`ErlangC(rho, servers)` uses log-domain summation. Let `a=Cρ`; denominator `D=Σ(k=0..C−1)a^k/k! + a^C/(C!(1−ρ))`; then `P0=1/D`, `Pwait=[a^C/(C!(1−ρ))]/D`. Source computes log terms with `LogAdd`, then exponentiates with underflow reported unavailable. Pn is not a general metric: `QueueingAnalysisResult.ProbabilityOfSystemSize(n)` supplies geometric `(1−ρ)ρ^n` only when `HasGeometricStationarySystemSize` is true, set for stable M/M/1 (including C=1 MMC). For M/G/1, general models and multi-server models, no Pn is claimed.

`StatisticsCollector` independently calculates observed all-servers-busy fraction from reconstructed service-segment overlap area / observation time; that is a finite-run empirical time fraction, not a theory formula. Per-server utilization is busy time/current observation time; idle fraction is `1−utilization` in `ServerResult`. Exact general-model approximations are status-tagged `Approximate`; normal effective-moment dependencies are also classified approximate. Relevant tests: `QueueingAnalysisTests.CaseA_Mm1ExactReferenceAndSystemSizeProbability`, `CaseB_Mg1PollaczekKhinchineReference`, `CaseC_Mmc3ErlangCReference`, `CaseD_Mgc2...`, `CaseE_Ggc3...`, `CaseG_Priority...`, and `CaseF_Gg1UsesEffectivePositiveTruncatedNormalMoments`.

Priority M/M/1 is preemptive-resume, lower numeric priority wins, FIFO ties. For ordered classes with probabilities `p_i`, total `ρ`, cumulative load `R_i=ρΣ(j≤i)p_j`, previous cumulative load `R_(i−1)`, code computes class turnaround `W_i=E[S]/((1−R_(i−1))(1−R_i))`, total waiting `Wq_i=W_i−E[S]`, class arrival rate `λ_i=p_i/E[A]`, `L_i=λ_iW_i`, and queue population `Lq_i=λ_iWq_i`. Class `P0`/aggregate waiting probability are not calculated by these priority formulas. `AnalyzePriorityClasses` labels these exact under its M/M/1 preemptive-resume assumptions.

## 2. Manual customer CSV import

Confirmed functional source path, not missing: `Views/SimulationSetupView.xaml` line 86 declares `Command="{Binding ImportManualCsvCommand}"`. `[RelayCommand] private void ImportManualCsv()` in `SimulationSetupViewModel.cs` creates a WPF `Microsoft.Win32.OpenFileDialog`, accepts CSV/all files, reads nonblank lines, optionally skips a nonnumeric first cell as a header, splits rows on commas, parses invariant-culture `ID,arrival,service[,priority]`, replaces the manual rows, enables manual mode, and reports success/failure. There is no separate dialog service; the dialog is invoked directly from the ViewModel. `BuildConfiguration` passes rows through `ManualCustomerDataset`, whose validation enforces positive unique IDs, nonnegative nondecreasing arrivals, and positive finite service times.

Parser limitations confirmed: simple `Split(',')` (no quoted CSV/escaped commas); requires at least three fields; optional fourth priority defaults to 0; extra fields are silently ignored; blank rows skipped; input order retained. Import itself replaces rows before full dataset validation, so malformed numerical shape can be reported at import, while semantic ID/time checks are enforced on configuration build/preview.

Tests found in `SetupViewModelTests`: manual examples, order/validation, export, and distribution parsing; no test invokes `ImportManualCsvCommand` or its file dialog/parser. Thus implementation is present and command-bound, but automated import coverage is absent. The audit’s former “no import path found” statement was incorrect.

Existing binaries: `src/QueueSimulator.Desktop/bin/Debug/net10.0-windows/QueueSimulator.Desktop.exe` (2026-12-05 20:21:46 +05), Release framework-dependent (21:58:09), Release `win-x64` (22:06:36); all report file/product version 1.0.0.0/1.0.0. Source and these output timestamps are close, but there is no source-control commit ID, build manifest, PDB/source hash comparison, or screenshot executable path. Therefore exact binary-to-source identity is unverified. Screenshot button does agree with current XAML.

## 3. RNG and sampling feature inventory

Simulation source in `Engine/Random`: `SeededRandomSource` wraps `System.Random(seed)`; samplers implement exponential, deterministic, uniform, positive-truncated normal, Gamma, Erlang, and equal-weight empirical raw-observation selection. No explicit configurable LCG (`a,c,m`), binomial sampler, cumulative probability table, or educational RNG demonstration was found. Exponential uses inverse transform `−ln(U)/rate`; normal uses Box–Muller; Gamma uses Marsaglia–Tsang; Erlang delegates to Gamma with integer shape; empirical selects a uniformly random index from the observations. This is simulation sampling code, not a general RNG teaching screen.

Poisson exists in the goodness-of-fit subsystem as a discrete reference/count distribution and independent synthetic sample method (`GoodnessOfFitService.SamplePoisson(mean, uniform)` inverse CDF). It is not a simulation arrival-count process or engine sampler. Simulation Poisson arrivals are modeled by exponential interarrival times. Categorical probabilities exist for chi-square and priority assignment uses cumulative probability accumulation over ordered class weights, but neither is a reusable cumulative distribution lookup table. No binomial method exists.

## 4. Built-in datasets and supplied course case

Exactly two built-in datasets are declared in `SimulationSetupViewModel.ManualExamples`:

**Priority preemption reference** (MM1, one server, PreemptivePriority):

| ID | Arrival | Service | Priority |
|---:|---:|---:|---:|
|1|0|8|3|
|2|2|4|2|
|3|3|2|1|
|4|4|1|1|

Its expected outputs are concretely asserted by `PreemptivePriorityTests.MandatoryReferenceCase_MatchesHandCalculatedCustomersSegmentsAndPriorityStatistics`: completion horizon 15; busy time 15; queue area 11; system area 26; utilization 1; initial-wait probability .25; any-wait probability .75; averages waiting 2.75, turnaround 6.5, response .25. Gantt segments: C1 S1 [0,2) preempted; C2 [2,3) preempted; C3 [3,5); C4 [5,6); C2 [6,9); C1 [9,15). Priority-class assertions are also in that test.

**Two-server parallel example** (MMC, two servers, FCFS):

| ID | Arrival | Service | Priority (default) |
|---:|---:|---:|---:|
|1|0|4|0|
|2|0|3|0|
|3|1|2|0|
|4|5|1|0|

Expected behavior is parallel service of the first two simultaneous arrivals; test `SetupViewModelTests.ExplicitManualExampleRunsOnlySuppliedCustomers` asserts four supplied customers complete and no random arrivals are added. Further engine behavior for multi-server scenarios is covered by `MultiServerDeterministicTests`.

The supplied ten-customer course priority dataset is **not** present in the built-in list or priority test fixture. The only built-in priority case is the four-customer dataset above. The expected values 44.0/31.6/29.6/12.4 and completion time 124 therefore are not current source assertions and remain unverified against the engine in this audit. The source tie rule is lower integer priority first, then original `ArrivalSequence`, then enqueue sequence; equal priorities do not preempt. Simultaneous departures precede arrivals. The given dataset has no equal-time arrivals, so input-order tie behavior does not affect its arrival ties.

## 5. Observed statistic calculations and labels

All core calculations are in `StatisticsCollector.BuildStatistics`:

```csharp
avgWaiting = completed.Count > 0 ? completed.Average(c => c.WaitingTime ?? 0) : 0;
avgTurnaround = completed.Count > 0 ? completed.Average(c => c.TurnaroundTime ?? 0) : 0;
avgResponse = completed.Count > 0 ? completed.Average(c => c.ResponseTime ?? 0) : 0;
avgInterarrival = _interarrivalCount > 0 ? _interarrivalSum / _interarrivalCount : 0;
avgQueueLength = currentTime > 0 ? totalQueueArea / currentTime : 0;
avgNumberInSystem = currentTime > 0 ? totalSystemArea / currentTime : 0;
utilization[server.Id] = currentTime > 0 ? Math.Clamp(totalBusy / currentTime, 0, 1) : 0;
overallUtilization = observedCapacityTime > 0 ? observedBusyTime / (servers.Count * currentTime) : 0;
ProbabilityAnArrivalWaited = totalArrivals > 0
    ? (waitedCustomerIds.Count + waitingArrivalCandidates.Count) / (double)totalArrivals : 0;
ProbabilityCustomerExperiencedAnyWaiting = totalArrivals > 0
    ? count(allCustomers where GetWaitingTimeAt(currentTime)>0)/(double)totalArrivals : 0;
```

Average waiting, response, turnaround use **completed customers**. Response uses their first service start minus arrival; property is null before service starts. The code’s `?? 0` does not add unfinished customers because the source list is `_completedCustomers`. Interarrival first arrival has null interarrival and is excluded; each subsequent admitted arrival contributes `max(0,current−previous)` and count +1. Thus N arrivals yield N−1 gaps (unless only one, then reported average 0).

Queue/system areas use old state × elapsed time at each change plus the current-state tail through the snapshot time, divided by current time. Queue changes are recorded on enqueue/dequeue. System count changes on arrival/completion. At horizon, snapshots include tails through the horizon; unfinished customers are not inserted into completed-customer averages.

Per-server utilization uses completed busy time plus ongoing current segment, divided by horizon and clamped [0,1]. Idle time=`horizon−busy`; idle fraction is implicit `1−utilization`, not a separately named probability field. Overall utilization is sum of per-server busy time / (`C·horizon`). Initial-wait probability tracks arrivals that waited before first service; any-wait includes post-preemption waiting via `GetWaitingTimeAt`.

Dashboard labels say “First-service delay / any total delay”; Results summary says initial wait excludes later interruptions and any wait includes interruptions; CSV summary exports both with definitions. This is consistent. Response average is completed cohort only as the XML summary docs and result labels specify. Priority statistics average completed members of each class and retain admitted/completed/unfinished counts.

## 6. Distribution parameters and moments

`DistributionEditorView.xaml` is the actual setup UI. Exponential: rate per selected time unit. Deterministic: mean duration. Uniform: min/max. Normal: entered mean and standard deviation. Gamma UI: mean and variance; model also permits direct shape/scale fields in `DistributionConfiguration`, but the standard editor does not expose direct shape/scale controls. Erlang: integer shape k and rate. Empirical: raw comma-separated observations. `General` is a model category, not selectable as a sampler. No direct variance input for Normal; no direct mean input for Exponential/Erlang; no weighted empirical frequencies.

Gamma mean/variance converts to `shape=mean²/variance`, `scale=variance/mean`; direct gamma shape/scale exists in the Core model/factory but not the visible editor.

Normal sampling repeatedly draws `mean + sd·Z` until finite and strictly positive, max 10,000 tries. Let `α=−μ/σ`, `η=φ(α)/(1−Φ(α))`; effective moments are `μ_eff=μ+ση`, `σ²_eff=σ²(1+αη−η²)` (variance clamped at zero). `NormalSampler` approximates CDF via an erf polynomial. Queueing theory builds sampler moments, and any result depending on Normal is marked `Approximate`; normal truncation also affects stability/load values. The UI’s entered mean/sd are parameters of the underlying untruncated normal before rejection, not the resulting positive-truncated moments.

Empirical sampler chooses a raw observation uniformly; moments are population moments over list entries, so duplicates implicitly act as integer frequencies. There is no explicit frequency/probability field or cumulative lookup table.

## 7. Goodness-of-fit procedures

Chi-square is `GoodnessOfFitService.Test`; CDF/PMF/bin probability and chi-square tail calculations are `DistributionCdfService`. Chi-square references: Categorical, Poisson, Exponential, Uniform, Normal, PositiveTruncatedNormal, Gamma, Erlang. Deterministic and Empirical return NotApplicable. Discrete categorical/Poisson are count/category support; continuous families use intervals. Raw continuous automatic bins use theoretical quantiles into 2–10 equal-probability groups, with one “all observations” group if fewer than two expected minimum groups fit. Custom boundaries become `(-∞,b0)`, `[bi,bi+1)`, and `[blast,+∞)`. Discrete Poisson automatic bins enumerate 0 through `max(4,ceil(max observation))` capped at 100,000, then upper tail; custom cuts must be consecutive integer starts beginning at 1, yielding singleton bins from 0 and a final `>=cut` tail. Categorical bins map indexed categories and supplied probabilities.

Expected probability comes from CDF differences/Poisson PMF. Adjacent positive-probability bins accumulate until expected count reaches configured minimum (default is UI-defined); a trailing undersized group merges backward when possible. Statistic is `Σ(O−E)²/E`; impossible observed support with zero null probability returns infinite statistic and rejects. df=`number of positive-probability final pooled bins−1`; no parameter subtraction because fixed-parameter calibration only. Sample n<10, <2 positive bins, or inadequate final expected count suppresses inference. Estimated raw parameters are fitted for Exponential (rate 1/mean), Normal (sample mean/population sd), Uniform (sample min/max), Gamma (shape mean²/variance, scale variance/mean), Poisson (mean), Erlang (fixed shape and rate shape/mean). But fitted chi-square reports inference unavailable; grouped-data fitting is unsupported. Fixed-parameter p-value is right-tail chi-square survival via regularized gamma; critical value is numerically inverted. Reject if p<alpha.

KS supports continuous Exponential, Uniform, Normal, PositiveTruncatedNormal, Gamma, Erlang with raw observations. Deterministic/empirical/discrete Poisson/categorical and frequency-table input are not applicable. Statistic uses sorted observations and empirical lower/upper steps, `D+=max(i/n−F(x_i))`, `D−=max(F(x_i−)−(i−1)/n)`, `D=max`. Ties are grouped for step calculations and reported. Fixed parameters use exact Durbin matrix calibration through n=200; above that Stephens-corrected asymptotic calibration. Estimated-parameter KS supports refitted parametric bootstrap only for Exponential, Normal, Gamma, Erlang; Uniform endpoint MLE and truncated-normal MLE are not implemented. Each replicate refits; `p=(1+exceedances)/(B+1)`, MC SE `sqrt(p(1−p)/(B+1))`, critical value empirical `(1−alpha)` quantile. Max bootstrap reps 50,000. Fitted unsupported families report observed D but no calibrated decision.

The user can inspect full intermediate tables: chi-square `DataGrid` includes labels, observed count, theoretical probability, expected, difference, squared difference, contribution, original pooled categories; KS screen includes each sorted observation, empirical CDF bounds, reference CDF, D+/D− values and maxima flags. Both have CSV export paths.

## 8. SDK, runtimes, tests, and executable provenance

`C:\Program Files\dotnet\dotnet.exe` exists (host file version 10.0.15). `dotnet --list-sdks` produced no SDK entries; `--list-runtimes` showed Microsoft.NETCore.App 10.0.15 and Microsoft.WindowsDesktop.App 10.0.15. There is also a user-local dotnet host at `C:\Users\P.Q\AppData\Local\Microsoft\dotnet\dotnet.exe` (timestamp 2026-10-29 20:00:48 +05), but SDK resolution is absent.

Test command attempted: `dotnet test QueueSimulator.slnx --configuration Release --no-build --no-restore --verbosity minimal`. It did not run: dotnet reports no SDK and treats `test` as a nonexistent application. Therefore **current test result: not executed**. Compiled testhost files exist under `tests/*/bin/{Debug,Release}`, but without SDK/test runner invocation no current result is claimed.

Compiled app paths/times: Debug framework dependent 2026-12-05 20:21:46 +05; Release framework dependent 21:58:09; Release `win-x64` 22:06:36. File versions are generic 1.0.0.0. Runtimeconfig requests .NET 10.0.0; installed runtime 10.0.15 can satisfy it. Whether any particular screenshot/run used these binaries is unknown. Close timestamps and matching visible Import button are suggestive only; no content hash or build provenance links binary to exact current source.

## Evidence summary and corrections

- **Confirmed source:** Marchal G/G/1 is implemented; G/G/C multiplier matches `(Ca²+Cs²)/2`; CSV import is implemented and bound; only two manual examples exist; ten-row course case is absent from source fixtures; normal sampling is positive rejection/truncation; chi-square and KS distinctions above.
- **Confirmed tests in repository, not run now:** named formula, preemption, setup, visualization, GOF test methods cited above.
- **Unable to verify:** current test execution, screenshot’s exact executable, binary/source identity, ten-customer course outputs against engine, visual runtime behavior.
- **Correction to `PROJECT_TECHNICAL_AUDIT.md`:** the statement “no standalone manual-customer CSV import path was found” was wrong. Setup has a working command-bound parser; it lacks a dedicated automated import test and uses a simple comma split.

No application functionality or source files were changed. This report is the only file created by this follow-up.
