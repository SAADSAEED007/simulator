# Phase 13 Final Testing Report

## Environment

- Source: `D:\simultor`
- SDK: `C:\Users\P.Q\AppData\Local\Microsoft\dotnet\dotnet.exe`
- SDK version: 10.0.404
- Runtime: .NET 10.0.15, win-x64
- No .NET reinstall and no Windows security-policy changes.

## Build and tests

Command:

```powershell
C:\Users\P.Q\AppData\Local\Microsoft\dotnet\dotnet.exe build QueueSimulator.slnx --configuration Release --no-restore
C:\Users\P.Q\AppData\Local\Microsoft\dotnet\dotnet.exe test QueueSimulator.slnx --configuration Release --no-build --no-restore
```

Final Release result: build succeeded with 0 errors and 6 NU1701 compatibility warnings. Final automated result: 159 passed, 0 failed, 0 skipped; 144 core tests and 15 desktop tests.

## Scope exercised

The test suite covers all six Kendall modes, priority preemption/resumption, event ordering, shared server pools, seeded sampling, manual data, theory comparisons, visualization data, cost analysis, chi-square, KS exact/bootstrap paths, both statistical CSV exporters, ViewModels, and dashboard controls.

Live WPF UI Automation verified startup, navigation to Goodness of Fit, chi-square calculation, KS selection, Uniform/raw input selection, KS calculation, rendered KS summary/graph/table, a fitted-Normal KS bootstrap calibration and decision, all six Kendall modes through packaged validation/initialization/run completion, M/M/1 with PreemptivePriority, and a representative packaged M/M/1 run reaching t=100 with 69 completed customers before opening Results. The submission screenshots were opened and reviewed; one unrelated browser capture was replaced with an application screenshot, and the KS captures were refreshed to include the result graph and calculation table.

## Warnings and limitations

The build emits six Release NU1701 warnings (three legacy OpenTK/OpenTK.GLWpfControl/SkiaSharp.Views.WPF compatibility warnings from each of the Desktop and Desktop.Tests projects). The application launched and rendered charts during live smoke testing. Warnings were not suppressed. The self-contained win-x64 release was published and launched from its actual submission folder.
