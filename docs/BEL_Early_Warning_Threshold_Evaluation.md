# BEL early-warning threshold evaluation

**Decision on 26 December 2026. Retain the existing experimental settings. No new threshold qualified.** The two combinations with any correct warnings both detected exactly the same move on 9 December at 13:32 IST. The other 34 detected none. The apparent reduction in false alarms came with a severe loss of recall.

## Recorded evidence and replay are separate

SQL contained six BEL risk records for 24 December. Each was generated on 26 December, after its historical decision time. The strict time-of-generation check rejected all of them. Of 8,610 eligible decisions, zero had an actual contemporaneous pair. Recorded coverage is 0% and recorded precision, recall, F1 and false-positive rate are **undefined** for every combination. See [strict results](bel_thresholds/recorded.csv). Historical contemporaneous predictions cannot be created retroactively. No saved predictions were backdated, substituted or written.

All figures below are a **simulated as-of replay**. The model files were created December 26. Their training data ends November 18 after refitting on train and validation. The next 25 usable sessions, November 19 to December 24, were excluded from fitting but have already been examined in earlier audits. They cannot establish prospective performance. The replay ran December 26 at 12:09 UTC. The replay_ready column is a simulated clock, not an actual generation timestamp.

## Protocol

- Read the existing .NET warning service and five-minute pressure values and actual completed candles from the local API, with live collection disabled. Use the same 0.30% decline in close three minutes later as the earlier audit. Require all three later same-session closes. Labels are calculated after the session's features and decisions are frozen. Minute windows overlap and are not independent events.
- Run the unchanged BEL adapter on a growing prefix of finalized five-minute BEL and aligned context bars. The adapter verifies model hashes and feature order. Each five-minute close advances the simulated clock before a forecast can be consumed. Use it only for the matching five-minute input until the next bucket. No future or stale forecast is allowed. Assume zero inference delay for this simulation. Early warm-up, gaps and missing pressure reduce coverage. There were 1,342 distinct simulated model cutoffs. No minute features were supplied to the boosters.
- A warning requires all three values to meet or exceed their thresholds. Complete but disagreeing inputs return NO_TRADE. Missing evidence remains UNAVAILABLE. The existing dashboard renders these statuses. The production decision checks both the actual prediction creation time and its requested as-of time. Prediction time must be between input completion and the decision.
- Score all 36 combinations. Use five initial sessions, then four nonoverlapping five-session forward blocks. Before each block use only earlier complete sessions to rank candidates by F1, precision and fewer false positives. Require at least ten earlier alerts and two true positives just to nominate a candidate. No candidate passed even this initial screen. No adaptive threshold was deployed or selected. A repeatable benefit across later blocks cannot be shown from one hit. Fixed-grid tables are descriptive and include the initial five dates unless indicated.
- Count coverage as windows with all three inputs divided by all eligible windows. Precision is hits divided by warnings. Recall uses falls in covered windows. F1 is twice hits divided by warnings plus covered falls. FPR is false alarms divided by covered non-falls. A dash means undefined. Full-sample recall is also included in the CSV so excluded falls are visible. Warning frequency is provided separately as alert_rate.

## Comparison

| Method | Windows | Falls | Warnings | Hits | Precision | Recall | F1 | FPR |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Original score >= 5, all | 8610 | 38 | 2587 | 17 | 0.66% | 44.74% | 1.30% | 29.98% |
| Original score >= 5, matched coverage | 6410 | 22 | 1842 | 14 | 0.76% | 63.64% | 1.50% | 28.62% |
| Default 5 / 0.50 / 5, matched coverage | 6410 | 22 | 479 | 1 | 0.21% | 4.55% | 0.40% | 7.48% |
| 5 / 0.60 / 5, matched coverage | 6410 | 22 | 189 | 1 | 0.53% | 4.55% | 0.95% | 2.94% |

The default filter covered 6,410 of 8,610 decisions (74.45%). It produced 479 warnings, 478 false positives, 5,931 NO_TRADE decisions and 2,200 unavailable decisions. Sixteen of the 38 falls were outside coverage. Full-sample recall was 1/38 (2.63%). The lone hit had a minute score of 5, a five-minute selling score of 5 and simulated risk of 61.34%. Tightening either score excluded it. The risk booster was trained to predict a 15-minute low excursion. The three-minute close target is different. Raw model scores are uncalibrated.

## Forward blocks at unchanged defaults

The four test blocks contain 6,930 windows, 5,170 covered, 17 covered falls and 377 warnings with one hit. No prior-only nomination was made in any block. [All 144 fold rows](bel_thresholds/fold.csv).

| Held-out block | Covered / eligible | Coverage | Warnings | Hits | Falls covered | Precision | Recall | F1 | FPR |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 2026-11-27 to 2026-12-03 | 1240 / 1680 | 73.81% | 94 | 0 | 0 | 0.00% | - | 0.00% | 7.58% |
| 2026-12-04 to 2026-12-10 | 1300 / 1740 | 74.71% | 67 | 1 | 5 | 1.49% | 20.00% | 2.78% | 5.10% |
| 2026-12-11 to 2026-12-17 | 1315 / 1755 | 74.93% | 81 | 0 | 0 | 0.00% | - | 0.00% | 6.16% |
| 2026-12-18 to 2026-12-24 | 1315 / 1755 | 74.93% | 135 | 0 | 12 | 0.00% | 0.00% | 0.00% | 10.36% |

## All simulated combinations

Thresholds are minute score / five-minute model probability / five-minute selling pressure. [All aggregate metrics](bel_thresholds/overall.csv).

| Thresholds | Covered / eligible | Coverage | Warnings | Hits | Falls covered | Precision | Recall | F1 | FPR |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 5 / 0.50 / 5 | 6410 / 8610 | 74.45% | 479 | 1 | 22 | 0.21% | 4.55% | 0.40% | 7.48% |
| 5 / 0.50 / 6 | 6410 / 8610 | 74.45% | 252 | 0 | 22 | 0.00% | 0.00% | 0.00% | 3.94% |
| 5 / 0.50 / 7 | 6410 / 8610 | 74.45% | 172 | 0 | 22 | 0.00% | 0.00% | 0.00% | 2.69% |
| 5 / 0.60 / 5 | 6410 / 8610 | 74.45% | 189 | 1 | 22 | 0.53% | 4.55% | 0.95% | 2.94% |
| 5 / 0.60 / 6 | 6410 / 8610 | 74.45% | 114 | 0 | 22 | 0.00% | 0.00% | 0.00% | 1.78% |
| 5 / 0.60 / 7 | 6410 / 8610 | 74.45% | 80 | 0 | 22 | 0.00% | 0.00% | 0.00% | 1.25% |
| 5 / 0.70 / 5 | 6410 / 8610 | 74.45% | 35 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.55% |
| 5 / 0.70 / 6 | 6410 / 8610 | 74.45% | 19 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.30% |
| 5 / 0.70 / 7 | 6410 / 8610 | 74.45% | 14 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.22% |
| 5 / 0.80 / 5 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 5 / 0.80 / 6 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 5 / 0.80 / 7 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 6 / 0.50 / 5 | 6410 / 8610 | 74.45% | 301 | 0 | 22 | 0.00% | 0.00% | 0.00% | 4.71% |
| 6 / 0.50 / 6 | 6410 / 8610 | 74.45% | 166 | 0 | 22 | 0.00% | 0.00% | 0.00% | 2.60% |
| 6 / 0.50 / 7 | 6410 / 8610 | 74.45% | 121 | 0 | 22 | 0.00% | 0.00% | 0.00% | 1.89% |
| 6 / 0.60 / 5 | 6410 / 8610 | 74.45% | 114 | 0 | 22 | 0.00% | 0.00% | 0.00% | 1.78% |
| 6 / 0.60 / 6 | 6410 / 8610 | 74.45% | 71 | 0 | 22 | 0.00% | 0.00% | 0.00% | 1.11% |
| 6 / 0.60 / 7 | 6410 / 8610 | 74.45% | 52 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.81% |
| 6 / 0.70 / 5 | 6410 / 8610 | 74.45% | 20 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.31% |
| 6 / 0.70 / 6 | 6410 / 8610 | 74.45% | 13 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.20% |
| 6 / 0.70 / 7 | 6410 / 8610 | 74.45% | 9 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.14% |
| 6 / 0.80 / 5 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 6 / 0.80 / 6 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 6 / 0.80 / 7 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 7 / 0.50 / 5 | 6410 / 8610 | 74.45% | 96 | 0 | 22 | 0.00% | 0.00% | 0.00% | 1.50% |
| 7 / 0.50 / 6 | 6410 / 8610 | 74.45% | 64 | 0 | 22 | 0.00% | 0.00% | 0.00% | 1.00% |
| 7 / 0.50 / 7 | 6410 / 8610 | 74.45% | 48 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.75% |
| 7 / 0.60 / 5 | 6410 / 8610 | 74.45% | 36 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.56% |
| 7 / 0.60 / 6 | 6410 / 8610 | 74.45% | 27 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.42% |
| 7 / 0.60 / 7 | 6410 / 8610 | 74.45% | 21 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.33% |
| 7 / 0.70 / 5 | 6410 / 8610 | 74.45% | 3 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.05% |
| 7 / 0.70 / 6 | 6410 / 8610 | 74.45% | 3 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.05% |
| 7 / 0.70 / 7 | 6410 / 8610 | 74.45% | 2 | 0 | 22 | 0.00% | 0.00% | 0.00% | 0.03% |
| 7 / 0.80 / 5 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 7 / 0.80 / 6 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |
| 7 / 0.80 / 7 | 6410 / 8610 | 74.45% | 0 | 0 | 22 | - | 0.00% | 0.00% | 0.00% |

## Per-session results at the existing defaults

The first five sessions initialize the evaluation. [All 900 session and threshold rows](bel_thresholds/session.csv) and [minute decisions](bel_thresholds/decisions.csv) include the input values and availability information.

| Session | Covered / eligible | Coverage | Warnings | Hits | Falls covered | Precision | Recall | F1 | FPR |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 2026-11-19 | 248 / 336 | 73.81% | 3 | 0 | 0 | 0.00% | - | 0.00% | 1.21% |
| 2026-11-20 | 248 / 336 | 73.81% | 0 | 0 | 0 | - | - | - | 0.00% |
| 2026-11-23 | 248 / 336 | 73.81% | 61 | 0 | 1 | 0.00% | 0.00% | 0.00% | 24.70% |
| 2026-11-25 | 248 / 336 | 73.81% | 0 | 0 | 3 | - | 0.00% | 0.00% | 0.00% |
| 2026-11-26 | 248 / 336 | 73.81% | 38 | 0 | 1 | 0.00% | 0.00% | 0.00% | 15.38% |
| 2026-11-27 | 248 / 336 | 73.81% | 28 | 0 | 0 | 0.00% | - | 0.00% | 11.29% |
| 2026-11-30 | 248 / 336 | 73.81% | 9 | 0 | 0 | 0.00% | - | 0.00% | 3.63% |
| 2026-12-01 | 248 / 336 | 73.81% | 5 | 0 | 0 | 0.00% | - | 0.00% | 2.02% |
| 2026-12-02 | 248 / 336 | 73.81% | 1 | 0 | 0 | 0.00% | - | 0.00% | 0.40% |
| 2026-12-03 | 248 / 336 | 73.81% | 51 | 0 | 0 | 0.00% | - | 0.00% | 20.56% |
| 2026-12-04 | 248 / 336 | 73.81% | 20 | 0 | 2 | 0.00% | 0.00% | 0.00% | 8.13% |
| 2026-12-07 | 263 / 351 | 74.93% | 10 | 0 | 0 | 0.00% | - | 0.00% | 3.80% |
| 2026-12-08 | 263 / 351 | 74.93% | 1 | 0 | 2 | 0.00% | 0.00% | 0.00% | 0.38% |
| 2026-12-09 | 263 / 351 | 74.93% | 26 | 1 | 1 | 3.85% | 100.00% | 7.41% | 9.54% |
| 2026-12-10 | 263 / 351 | 74.93% | 10 | 0 | 0 | 0.00% | - | 0.00% | 3.80% |
| 2026-12-11 | 263 / 351 | 74.93% | 13 | 0 | 0 | 0.00% | - | 0.00% | 4.94% |
| 2026-12-14 | 263 / 351 | 74.93% | 24 | 0 | 0 | 0.00% | - | 0.00% | 9.13% |
| 2026-12-15 | 263 / 351 | 74.93% | 0 | 0 | 0 | - | - | - | 0.00% |
| 2026-12-16 | 263 / 351 | 74.93% | 40 | 0 | 0 | 0.00% | - | 0.00% | 15.21% |
| 2026-12-17 | 263 / 351 | 74.93% | 4 | 0 | 0 | 0.00% | - | 0.00% | 1.52% |
| 2026-12-18 | 263 / 351 | 74.93% | 15 | 0 | 3 | 0.00% | 0.00% | 0.00% | 5.77% |
| 2026-12-21 | 263 / 351 | 74.93% | 3 | 0 | 0 | 0.00% | - | 0.00% | 1.14% |
| 2026-12-22 | 263 / 351 | 74.93% | 42 | 0 | 0 | 0.00% | - | 0.00% | 15.97% |
| 2026-12-23 | 263 / 351 | 74.93% | 16 | 0 | 0 | 0.00% | - | 0.00% | 6.08% |
| 2026-12-24 | 263 / 351 | 74.93% | 59 | 0 | 9 | 0.00% | 0.00% | 0.00% | 23.23% |

## Reproduction and checks

Start NseMcpApi on 127.0.0.1:5193 with hosted collectors disabled as described in [the dashboard report](Angular_Market_Dashboard_Report.md). From the NiftyLightGBM_App project run the following in PowerShell. Use a separate output directory to preserve this recorded run.

~~~powershell
.\.venv\Scripts\python.exe -B -m src.bel_walk_forward --output .\reports\bel_walk_forward
~~~

The evaluation is read-only against SQL. It calls src.bel_api.predict locally. No retraining, model writes, database migration, order or live feed is involved. Keep the output CSVs separate from production PredictionHistory. The final fit metadata is in models/bel/evaluation.json. The risk model is BEL-RISK-50893a9f08ac62f1 and the direction model is BEL-DIRECTION-a2ce01c54dc20c20.

- .NET solution tests passed 110/110, including missing, late and disagreeing inputs.
- Angular tests passed 26/26 in six files using Vitest.
- Python pytest passed 402 tests and 163 subtests. New tests cover fold isolation, coverage, abstentions, bounded feature prefixes and expiration.
- Aggregate metrics were checked against session totals for all 36 combinations.

For prospective validation, capture predictions at each five-minute close with actual completion and generation timestamps. Evaluate at each subsequent eligible minute only after that forecast is available. Assess stability on new, untouched dates before considering a threshold change.
