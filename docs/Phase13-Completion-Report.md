# Phase 13 Completion Report

## Gate and backup

Phases 1–12 were reviewed against the source and regression suite. The corrected roadmap is used: Phase 10 cost analysis, Phase 11 chi-square, Phase 12 KS. A recoverable pre-correction source backup is available at `D:\QueueSimulator-backup-phase13-20261205-204853`.

## Implementation status

The final source contains the six Kendall modes, preemptive-resume priority M/M/1, FEL event engine, seeded distributions, manual datasets, theory comparisons, visual data, cost analysis, chi-square, and KS. The Phase 12 KS service is exposed in the WPF Goodness-of-Fit screen with fixed-parameter exact calibration and supported fitted-family bootstrap settings.

Priority average waiting-time and turnaround-time graph selections are implemented but remain provisional pending teacher confirmation. This is explicitly documented rather than presented as a confirmed external requirement.

## Build and test evidence

Release build command:

```powershell
C:\Users\P.Q\AppData\Local\Microsoft\dotnet\dotnet.exe build QueueSimulator.slnx --configuration Release --no-restore
```

Exit code: 0. Build errors: 0. Warnings: 6 NU1701 compatibility warnings involving OpenTK, OpenTK.GLWpfControl, and SkiaSharp.Views.WPF across the Desktop and Desktop.Tests projects. They were not suppressed. The application rendered successfully in live WPF smoke tests, so no confirmed runtime rendering defect was found.

Release test command:

```powershell
C:\Users\P.Q\AppData\Local\Microsoft\dotnet\dotnet.exe test QueueSimulator.slnx --configuration Release --no-build --no-restore
```

Exit code: 0. Results: 159 passed, 0 failed, 0 skipped: 144 core and 15 desktop tests.

Live WPF verification used the published executable. It verified startup, Cost Analysis navigation, Chi-square navigation/calculation, KS selection with Uniform/raw observations and rendered result, all six Kendall modes through validation/initialization/run completion, and M/M/1 with PreemptivePriority through run completion. A representative packaged M/M/1 run reached `t=100.0000` with 69 completed customers. The packaged executable was launched from its actual release folder.

## Independent references

- Pearson identical-frequency reference: observed `[20,20,20,20,20]`, expected `[20,20,20,20,20]`, χ² `0`, df `4`, p `1`.
- Pearson categorical reference: observed `[18,22,20,16,24]`, expected `[20,20,20,20,20]`, χ² `2`, df `4`, critical `9.4877290368`, p `0.7357588823428847`.
- KS Uniform reference: observations `[0.1,0.3,0.5,0.7,0.9]`, D+ `0.1`, D− `0.1`, D `0.1`, exact p `1`, critical approximately `0.563275`.
- Queueing reference: M/M/1 λ=8, μ=10 gives ρ=.8, Lq=3.2, L=4, Wq=.4, W=.5.

## Submission contents

- Source archive: `D:\QueueSimulator-Submission\source\QueueSimulator-source.zip`
- Runnable self-contained release: `D:\QueueSimulator-Submission\release-win-x64\QueueSimulator.Desktop.exe`
- Documentation: `D:\QueueSimulator-Submission\documentation\`
- Screenshots: `D:\QueueSimulator-Submission\screenshots\`
- Sample datasets: `D:\QueueSimulator-Submission\samples\`
- Final report: this file, copied into the documentation directory.

The source archive excludes generated `bin`, `obj`, `.vs`, temporary files, credentials, and unrelated machine files. Student, university, and instructor identity fields remain editable placeholders. No external upload was performed.

## Remaining limitations

The legacy graphics dependencies retain NU1701 warnings. General fitted statistical inference is intentionally withheld where calibration is not implemented. The KS CSV export includes observation-level CDF/discrepancy calculations and a calibration summary. Confidence intervals are not a general application feature, although seeded long-run replication checks are included in the test suite. Phase 13 is complete subject to filling the editable identity fields and any teacher confirmation of the provisional priority graph selections.
