# Mathematical Reference

Use consistent time units. Let `lambda` be arrival rate, `mu` per-server service rate, `c` server count, `a=lambda/mu` offered load, and `rho=a/c`. Stability requires `a<c` (equivalently `rho<1`). Critical/overloaded systems have no finite stationary queue/waiting means in the analysis.

## Queueing theory implemented

### M/M/1

For stable FCFS M/M/1: `P0=1-rho`, `P(wait)=rho`, `Wq=rho/(mu-lambda)=E[S]*rho/(1-rho)`, `W=Wq+E[S]`, `Lq=lambda*Wq`, and `L=lambda*W`.

### M/G/1: Pollaczek–Khinchine

For Poisson arrivals and general service with squared service coefficient of variation `Cs^2`, `Wq=E[S]*rho*(1+Cs^2)/(2*(1-rho))`. The supported FCFS analysis reports `P0=1-rho`, `P(wait)=rho`, then derives `W`, `Lq`, and `L` using service mean and Little's law.

### G/G/1: Marchal

For squared arrival/service coefficients of variation `Ca^2` and `Cs^2`, the implemented equation is:

```text
Lq = rho^2 * (1+Cs^2) * (Ca^2 + rho^2*Cs^2)
     / (2*(1-rho)*(1 + rho^2*Cs^2))
Wq = Lq / lambda = Lq * mean interarrival time
```

`Lq` and `Wq` are approximations. `P0=1-rho` is exact for a stable work-conserving single server; arrival-based `P(wait)` is unavailable for non-Poisson arrivals. Exponential arrivals reduce to exact Pollaczek–Khinchine. Deterministic interarrivals with shorter deterministic service are an exact no-wait special case.

### M/M/C: Erlang C

For `a=lambda/mu`, `rho=a/c<1`:

```text
P0 = [sum(n=0..c-1, a^n/n!) + a^c/(c!*(1-rho))]^-1
Pw = [a^c/(c!*(1-rho))] * P0
Wq = Pw / (c*mu-lambda)
W = Wq + 1/mu
Lq = lambda*Wq; L=lambda*W
```

The implementation evaluates Erlang-C sums in log space. For M/M/C, `Pw` equals the fraction of time all servers are busy.

### M/G/C and G/G/C adjustments

M/G/C uses `Wq_adjusted = Wq(M/M/C) * (1+Cs^2)/2`. G/G/C uses `Wq_adjusted = Wq(M/M/C) * (Ca^2+Cs^2)/2`. General cases are labeled approximations. Baseline M/M/C `P0`/`Pw` are not presented as general-model probabilities; those are unavailable in the adjusted models. The M/M/C special cases are exact when the variability factors reduce to 1.

### Preemptive-resume priority M/M/1

Classes are ordered by ascending numeric priority (smaller number is higher). For class probability `p_i`, cumulative probability through class i is `q_i`, total load is `rho`, and `rho_i=rho*q_i`, with `rho_0=0`. The implementation uses `W_i=E[S]/((1-rho_(i-1))*(1-rho_i))`; `Wq_i=W_i-E[S]`; `lambda_i=p_i*lambda`; class queue/system means are `lambda_i*Wq_i` and `lambda_i*W_i`. It is exact only under its supported stochastic M/M/1 assumptions: identical exponential service across classes, independent assignment using configured probabilities, preemptive-resume, and FIFO within each class. Aggregate probability of an initial wait is not inferred from these priority mean formulas.

Priority simulation remains available outside M/M/1, but priority steady-state wait/queue/system theory is unavailable. For a stable single-server work-conserving model, `P0=1-rho` remains exact because priority changes service order, not whether a busy server works.

## Distribution inputs and moments

| Type | Parameterization | Effective mean and variance |
|---|---|---|
| Exponential | rate `r>0` or reciprocal mean | `1/r`; `1/r^2` |
| Deterministic | duration `d>0` | `d`; `0` |
| Uniform | `0<=u<v` | `(u+v)/2`; `(v-u)^2/12` |
| Normal | entered mean `m>0`, SD `s>0`; reject/resample `X<=0` | moments of `N(m,s^2)|X>0`, numerically approximated; not raw `m,s^2` generally |
| Gamma | mean `m`, variance `v`; shape `m^2/v`, scale `v/m` | `shape*scale`; `shape*scale^2` |
| Erlang | integer shape `k>=1`, rate `r>0` | `k/r`; `k/r^2` |
| Empirical | list of positive observations, uniform index selection | population mean and variance of the list |
| Discrete Poisson interval | `K~Poisson(lambda)`, duration `T=K*Delta` | `lambda*Delta`; `lambda*Delta^2`; zero allowed |

Independent exponential interarrival gaps at rate `lambda` represent the ordinary continuous Poisson arrival process. The discrete Poisson option instead converts integer Poisson counts per step to quantized gaps; it can create simultaneous arrivals and is not needed to model standard Poisson arrivals.

## Simulation statistics: cohorts and windows

- Average waiting, response, and turnaround: completed customers only. Response is first service start minus arrival; total waiting includes later queue delays after a preemption.
- Average required service duration: all admitted customers, including unfinished ones.
- Average interarrival: gaps between adjacent admitted arrivals. First arrival has no preceding gap and is excluded.
- Per-server utilization: server busy time divided by observation duration; ongoing busy work is included up to the horizon.
- Overall capacity utilization: total observed busy server-time divided by `c * observation duration`.
- Initial-wait probability: arrival-based fraction delayed before first service.
- Any-wait probability: admitted-customer fraction with positive total waiting, including after preemption.
- Average queue and number in system: exact time-weighted population areas over the window from time zero to current observation time.
- Throughput: completed count divided by observation time. Unfinished customers remain visible but do not contribute to completed-customer means.

Finite-run statistics may differ from steady-state formulas because of initialization, finite sample variation, horizon truncation, and different cohorts/windows.
