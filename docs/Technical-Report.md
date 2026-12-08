# QueueSimulator Technical Project Report

## Title page

**Project:** QueueSimulator — Discrete-Event Queueing System Simulator  
**Student:** ______________________________  
**Student ID:** ____________________________  
**University / Department:** _______________  
**Course / Instructor:** ____________________  
**Submission date:** _______________________

## Abstract

QueueSimulator is a desktop WPF application that models single-server and shared multi-server queues with a deterministic future event list. It supports six Kendall queueing families, a preemptive-resume priority M/M/1 workflow, manual finite datasets, seeded stochastic sampling, analytical comparisons, visualization, cost optimization, Pearson chi-square testing, and the continuous one-sample Kolmogorov–Smirnov test. The implementation separates the Core contracts/models, Engine simulation and analysis services, and Desktop view models/views.

## Objectives and scope

The project objective is to make queueing-system behavior observable and mathematically checkable. The scope includes FCFS, shared server pools, multiple supported duration distributions, priority preemption, finite-horizon/count termination, analytical steady-state metrics, and educational statistical diagnostics. It does not claim that every arbitrary distribution/model combination has an exact closed-form theory; unsupported or approximate cases are labeled rather than silently presented as exact.

## Queueing theory

Supported modes are M/M/1, M/G/1, G/G/1, M/M/C, M/G/C, G/G/C, and preemptive-resume priority M/M/1. A simulation is a finite sample path. The analytical view is a stationary prediction under model assumptions. They must not be interpreted as the same quantity: simulation results depend on seed, warm-up, horizon, and sample variability, while theoretical values assume the configured stochastic model and stability.

The engine uses a future event list ordered by time, event precedence, and sequence number. Departures are processed before equal-time arrivals. A shared queue dispatches waiting customers to any available server. Preempted service stores remaining work and resumes it later; obsolete departure events are removed or ignored.

## Architecture

`QueueSimulator.Core` contains abstractions, immutable records, enums, and domain state. `QueueSimulator.Engine` contains samplers, FEL simulation, statistics, queueing analysis, cost analysis, visualization-data preparation, chi-square, and KS services. `QueueSimulator.Desktop` contains WPF views, CommunityToolkit view models, LiveCharts visualizations, navigation, and CSV exporters. Microsoft dependency injection composes the application.

Workflow: Setup → validated `SimulationConfiguration` → engine initialization → FEL event loop → immutable snapshot → statistics/visualization/theory comparison. Analysis tools consume either the configuration, the snapshot, or explicit observations and do not substitute one kind of data for another.

## UI and visual diagnostics

The UI provides setup, dashboard controls, results tables, analytics graphs, Gantt server lanes, cost analysis, and Goodness-of-Fit analysis. Gantt output preserves idle lanes, parallel service, resumed segments, simultaneous events, and horizon-truncated service. Priority average waiting and turnaround graphs are implemented as provisional selections pending teacher confirmation.

## Cost and statistical analysis

Cost analysis uses theoretical Lq or L according to the selected cost basis and reports operating, customer-delay, and total rates. Finite-run cost uses time-weighted queue/system areas over the observed horizon. Chi-square uses Pearson contributions after explicit expected-frequency pooling. KS computes the empirical CDF discrepancies and uses exact fixed-parameter calibration or a refitted bootstrap where supported. Invalid, discrete, grouped, fitted-without-calibration, unstable, and approximate cases are exposed through validity and warning fields.

## Validation and testing

The final Release regression run contains 144 core tests and 15 desktop tests, all passing. The suite covers hand-calculated DES traces, event ordering, preemption and remaining work, server pools, stochastic reproducibility, queueing formulas, cost references, chi-square references, KS references/bootstrap, both statistical CSV exporters, ViewModels, and Dashboard controls. Independent references include the identical Pearson case (χ²=0, df=4, p=1), the five-category Pearson case (χ²=2, df=4, p=0.7357588823428847), and the five-point Uniform KS case (D=0.1, p=1, critical≈0.563275).

Long-run stochastic checks use seeded replications with warm-up and report sampled-versus-theory values in the test output for M/M/3. These checks are consistency checks, not proofs of equality. Confidence intervals are not displayed as a general product feature; this is a limitation for future research-quality experimentation.

## Limitations

Exact theory is unavailable for some general distributions and fitted statistical models. The dedicated KS CSV records each sorted observation's theoretical/empirical CDF values and D+/D− contributions, plus calibration, decision, and warning fields. The six legacy third-party graphics packages produce NU1701 compatibility warnings under net10.0-windows; the built application rendered successfully in live WPF smoke tests, but the warnings remain documented. Priority summary graphs remain provisional pending teacher confirmation.

## References

1. Gross, D., Shortle, J. F., Thompson, J. M., and Harris, C. M., *Fundamentals of Queueing Theory*, 4th ed., Wiley, 2008.
2. Law, A. M., *Simulation Modeling and Analysis*, 5th ed., McGraw-Hill, 2015.
3. NIST/SEMATECH, *e-Handbook of Statistical Methods*, sections on chi-square goodness-of-fit and Kolmogorov–Smirnov tests, National Institute of Standards and Technology.
