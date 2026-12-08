# Known Limitations

- Release builds emit existing `NU1701` warnings for OpenTK 3.3.1, OpenTK.GLWpfControl 3.3.0, and SkiaSharp.Views.WPF 3.119.2 using .NET Framework target assets for a .NET 10 WPF application. Build/tests passed, but compatibility risk remains.
- The self-contained Windows x64 package was launched on the development computer. A clean-machine test was not performed, so clean-machine compatibility is not claimed.
- Priority-specific steady-state analysis is implemented only for stochastic preemptive-resume M/M/1. Other priority configurations are simulated, but priority-specific theoretical wait/queue/system values are unavailable.
- General M/G/C and G/G/C analysis uses labeled M/M/C baseline adjustments. Exact general-model empty/waiting probabilities are unavailable where not derived.
- Normal samples are positive-truncated by rejection sampling; theory uses a numerical approximation to those moments.
- Discrete Poisson lambda is limited to `(0,700]`. At very small lambda, double precision can round away rare nonzero counts. One million consecutive zero intervals triggers a guard exception to prevent nonprogress in horizon-only runs.
- Empirical simulation sampling accepts raw positive observations with equal weight per row, not explicit frequency/probability weights.
- RNG uses seeded `System.Random`; same configuration and seed reproduce under a consistent runtime, but bit-for-bit sequences across .NET runtime versions are not promised.
- Non-preemptive priority exists in a Core enum but is not offered by Setup and queueing analysis rejects it.
- Manual datasets are finite supplied event lists and do not have stochastic steady-state theory.
- The delivery is a folder-based ZIP, not an installer. Normal simulation use requires no network; source builds need .NET 10 SDK and package restore/cache.
