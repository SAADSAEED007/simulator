# Viva Preparation Guide

## Core questions

**What does Kendall notation mean?** The first symbol describes arrivals, the second service times, and the suffix describes the number of parallel servers; for example M/M/1 is Poisson arrivals, exponential service, one server.

**What is stability?** M/M/1 requires ρ=λ/μ<1; M/M/C requires λ/(Cμ)<1. Critical and overloaded systems do not have finite stationary delay metrics, although finite simulations can still be run.

**Why use a DES?** The future event list advances directly from event to event, which is efficient and exposes exact event ordering, simultaneous events, interruptions, and horizon truncation.

**What is the difference between waiting, response, and turnaround?** Waiting is time before first service; response is first-service start minus arrival; turnaround/time in system is departure minus arrival. A preempted customer can have additional waiting after first service begins.

**How does preemptive-resume work?** The active customer's completed work is recorded, remaining work is retained, and a higher-priority arrival starts service. On resumption only the remaining duration is scheduled.

**What is the FEL?** The future event list contains scheduled arrivals, departures, and termination events ordered chronologically, with explicit precedence for equal timestamps.

**How is randomness controlled?** Seeded sources make equivalent configurations reproducible. Independent goodness-of-fit generation uses a separate seed and does not consume the simulation stream.

## Mathematical and statistical questions

**What is L versus Lq?** L includes the customer in service; Lq counts only those waiting. Little's law connects them to W and Wq under matching stable conditions.

**Which formulas are exact?** M/M/1, M/G/1 Pollaczek–Khinchine, and M/M/C Erlang-C are exact under their assumptions. G/G/1, M/G/C, and G/G/C outputs are approximations and labeled accordingly.

**Worked M/M/1 example:** λ=8, μ=10 gives ρ=.8, Lq=3.2, L=4, Wq=.4 hours, and W=.5 hours.

**Worked cost example:** with two servers, operating rate 250 per server-hour and Lq=16/105, queue cost 1000 per customer-hour gives total rate `500 + 1000(16/105) = 652.380952...`.

**What does chi-square test?** It compares observed grouped counts with expected probabilities. A large right-tail statistic is evidence against the specified reference, subject to expected-count and parameter-calibration assumptions.

**What does KS test?** It compares the empirical CDF of continuous raw observations with a reference CDF using the largest vertical discrepancy D. It is not silently applied to discrete or grouped data.

## Project questions

**Why separate Core, Engine, and Desktop?** Core keeps contracts and domain models independent; Engine implements simulation and analysis; Desktop handles WPF presentation and user interaction. Dependency injection keeps services replaceable and testable.

**What are the limitations?** Some general queueing models use approximations, fitted statistical inference is not universally calibrated, the priority graphs need teacher confirmation, and third-party chart dependencies remain warning-prone on net10.0-windows.
