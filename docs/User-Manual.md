# QueueSimulator User Manual

## Start and navigate

Launch `QueueSimulator.Desktop.exe`. The left navigation opens Dashboard, Simulation Setup, Simulation Results, Analytics and Graphs, Cost Analysis, and Goodness of Fit.

## Configure a simulation

1. Select one of M/M/1, M/G/1, G/G/1, M/M/C, M/G/C, or G/G/C.
2. Set the time unit. Rates are per selected time unit; duration parameters and manual times are converted with the unit.
3. Select arrival and service distributions. Exponential uses a rate; Uniform uses bounds; Gamma uses shape and scale; Erlang uses integer shape and rate; Normal is represented by the simulator's positive-truncated duration model where applicable.
4. Choose a maximum customer count, time horizon, or both. At least one termination condition is required for stochastic runs.
5. For a finite manual run, enable manual input and enter customer arrival and service requirements. Rows preserve simultaneous-arrival order.
6. For preemptive-resume priority, choose the priority discipline and enter non-negative priority probabilities summing to one. The priority model is a single-server M/M/1 workflow.

Use Run, Pause, Resume, Stop / keep partial results, Step one event, and Reset on the Dashboard. Reset clears the active run and all derived result state.

## Read results

Results distinguish waiting time, response time, turnaround/time in system, unfinished customers, remaining service, server utilization, and queue/system areas. A truncated service interval is not reported as completed. Analytics compares simulation observations with compatible theoretical metrics; unavailable or approximate theory values are labeled.

The Gantt chart shows server lanes and resumed service segments. The other charts show waiting time, arrival/interarrival information, turnaround, queue length, utilization, and priority summaries. Priority waiting/turnaround summaries are additional provisional views pending teacher confirmation.

## Cost analysis

Cost Analysis evaluates a bounded range of server counts using theoretical queueing results, compares named alternative service systems, and calculates observed finite-run accumulated costs. Select queue-waiting cost (Cw × Lq) or time-in-system cost (Ct × L), enter operating and customer rates, and keep cost and queue time units aligned. The optimizer reports stable eligible candidates only; the search is bounded, not a global optimization outside the chosen range. Export produces an invariant-culture CSV.

## Chi-square and KS tests

Open Goodness of Fit and select the test. Chi-square supports categorical, Poisson, and continuous frequency/raw-data workflows with expected-count pooling and explicit calibration limitations. KS is for continuous raw observations; it reports D+, D−, D, exact finite-sample calibration for fixed parameters through n=200, Stephens-corrected asymptotic calibration above that size, and refitted parametric bootstrap calibration for supported estimated families. Grouped frequency tables and discrete references are explicitly not classically applicable to KS.

Enter observations directly, generate an independent sample, or use service requirements/interarrival intervals from the current run. Do not enter cumulative arrival timestamps when testing interarrival intervals. The KS result includes the empirical/theoretical CDF graph, the maximum discrepancy marker, a per-observation calculation table, calibration details, and the test decision. CSV export includes every per-observation calculation and a summary row, including bootstrap replicate count and Monte Carlo standard error when applicable. Chi-square export includes pooled-bin calculations and its test summary.

## CSV and troubleshooting

CSV exports use invariant numeric formatting. If a stochastic command reports a validation error, check distribution parameters, time-unit consistency, termination criteria, priority probabilities, and that the selected analysis mode matches the supplied data. An empty or partial run is valid for inspection but may not support completed-cohort metrics.
