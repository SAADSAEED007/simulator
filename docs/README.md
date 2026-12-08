# QueueSimulator

QueueSimulator is a Windows WPF discrete-event queueing-system simulator for Simulation and Modeling coursework. It combines a future-event-list engine with queueing-theory analysis, visual diagnostics, cost analysis, Pearson chi-square testing, and the continuous one-sample Kolmogorov–Smirnov test.

## Current roadmap status

- Phases 1–9: simulation engine, distributions, visualization, multi-server and priority workflows.
- Phase 10: queueing cost analysis.
- Phase 11: Pearson chi-square goodness-of-fit testing.
- Phase 12: Kolmogorov–Smirnov testing, including WPF integration and bootstrap support for selected fitted continuous families.
- Phase 13: final QA, packaging, documentation, and submission evidence.

## Launch

Use the published Windows application in `release-win-x64` or run the source with the .NET 10 SDK:

```powershell
C:\Users\P.Q\AppData\Local\Microsoft\dotnet\dotnet.exe run --project src\QueueSimulator.Desktop\QueueSimulator.Desktop.csproj
```

The self-contained release does not require a separate .NET installation. See `User-Manual.md` for operation and `Technical-Report.md` for the design and mathematical scope.

## Submission notes

Student and university identity fields are intentionally left as editable placeholders. No credentials or private environment files are included.
