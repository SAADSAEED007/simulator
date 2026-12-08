# Mathematical Reference

Let λ be the arrival rate, μ the service rate, C the server count, ρ the traffic intensity, Lq the mean queue length, L the mean number in system, Wq the mean waiting time, and W the mean time in system.

## M/M/1

For ρ=λ/μ<1:

`Lq = ρ²/(1−ρ)`, `L = ρ/(1−ρ)`, `Wq = Lq/λ`, `W = Wq + 1/μ`, and `P0=1−ρ`.

## M/G/1

With service second moment E[S²] and ρ=λE[S]<1, Pollaczek–Khinchine gives:

`Wq = λE[S²]/(2(1−ρ))`, `Lq=λWq`, `W=Wq+E[S]`, and `L=λW`.

## G/G/1

The implementation uses the Marchal/Kingman-style variability approximation with arrival and service squared coefficients of variation. It is labeled approximate and is not reported as exact M/M/1 theory.

## M/M/C

Let `a=λ/μ` and `ρ=a/C`. For ρ<1:

`P0 = [Σ(k=0..C−1) a^k/k! + a^C/(C!(1−ρ))]⁻¹`.

Erlang-C waiting probability is `Pwait = [a^C/(C!(1−ρ))]P0`; then `Lq=Pwait ρ/(1−ρ)`, `Wq=Lq/λ`, `L=Lq+a`, and `W=L/λ`. The implementation uses stable log-domain calculations for large C and marks underflow/unavailable values.

## M/G/C and G/G/C

The implementation applies variability adjustments to the M/M/C waiting result using the configured effective arrival/service moments. These values are explicitly classified approximate.

## Priority M/M/1

Preemptive-resume priority preserves remaining service at each interruption. Class-wise results use the implemented priority formulas and aggregate consistently with the ordinary M/M/1 reference in the tested cases. Equal-priority customers retain FIFO order.

## Costs

Steady-state queue-waiting cost rate is `Cw Lq`; time-in-system cost rate is `Ct L`; operating cost is `C × operating-rate`. Observed finite-run costs use `area = time-weighted-average × horizon`, then add operating and selected customer cost. Unstable and unavailable analytical metrics are not treated as finite optimization candidates.

## Chi-square

For pooled bins with observed Oi and expected Ei, `χ² = Σ (Oi−Ei)²/Ei`, with `df = number of positive-probability final bins − 1` for fixed parameters. The p-value is the upper-tail probability `P(Χ²_df ≥ χ²_observed)`. Expected frequencies are not rounded. Low expected bins are pooled and fitted-parameter calibration is withheld unless a calibrated procedure exists.

Reference checks: O=`[20,20,20,20,20]`, E=`[20,20,20,20,20]` gives χ²=`0`, df=`4`, p=`1`; O=`[18,22,20,16,24]`, E=`[20,20,20,20,20]` gives χ²=`2`, df=`4`, p=`2e⁻¹(1+1)=0.7357588823428847`.

## KS

For sorted observations x(1), …, x(n) and reference CDF F, let `Fn(x)` be the empirical CDF. If an observation x occurs once at sorted rank i, `Fn(x−)=(i−1)/n` and `Fn(x)=i/n`. If equal observations occupy sorted ranks a through b, the values at their shared x are `Fn(x−)=(a−1)/n` and `Fn(x)=b/n` for every row in that tie group. The implementation uses these group boundaries so tied rows do not receive artificial rank-level CDF values.

`D+ = maxₓ(Fn(x) − F(x))`, `D− = maxₓ(F(x) − Fn(x−))`, and `D=max(D+,D−)`.

The KS screen plots F and the empirical step function on the same axes, marks one location attaining each maximum, and flags every tied maximizing row in the calculation table and CSV. It lists each sorted observation, both empirical CDF values, F(x), and both contributions. Fixed continuous references use the exact finite-sample Durbin distribution through n=200 and the Stephens-corrected asymptotic distribution above that limit. With fitted Normal, Exponential, Gamma, or Erlang parameters, parametric bootstrap samples are generated from the fitted null, parameters are refitted for every replicate, `p=(1+exceedances)/(B+1)`, and the critical value is the empirical (1−α) bootstrap quantile. Monte Carlo standard error is `sqrt(p(1−p)/(B+1))`. Other fitted families, discrete references, and grouped-frequency cases do not receive unsupported KS inference. A valid test rejects when p<α; otherwise it reports fail to reject.
