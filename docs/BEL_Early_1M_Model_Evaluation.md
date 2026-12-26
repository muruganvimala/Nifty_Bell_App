# BEL one-minute early-fall model evaluation

**No threshold qualified for either target. The API returns NO_TRADE with the actual model score.** Across all held-out forward blocks neither booster reached 0.50. Every ML and combined cutoff from 0.50 through 0.90 yielded zero alerts. High accuracy here simply reflects the frequency of negative examples. With no warnings precision is undefined, recall is zero and balanced accuracy is 50% on samples containing both classes.

This is a historical experiment on stored candles. The final 25 sessions were held out during fitting and threshold nomination. Earlier work has examined these dates. This is not prospective evidence of an early warning. Overlapping labels are dependent. The outputs have not been calibrated on future data.

## Inputs and labels

The export contained 121 sessions with rule observations. Of 44,310 stored BEL minutes, 30,911 provided complete features and aligned five-minute pressure and index context. The remainder include warm-up, gaps, missing context or other eligibility exclusions. The two label windows are removed independently at the end of each valid prefix.

| Target | Eligible | Negative | Positive | Positive rate | Dropped for label window |
|---|---:|---:|---:|---:|---:|
| A | 30548 | 30477 | 71 | 0.232% | 363 |
| B | 30306 | 26317 | 3989 | 13.162% | 605 |

A requires a closing decline strictly greater than 0.30% after three minutes. B requires at least a two-ATR decline to any subsequent low in the next five minutes. These measure different outcomes. A warning score of at least five defines the existing rule. The combination additionally requires the probability cutoff. Comparisons use the same rows within each target. See the [protocol](BEL_Early_1M_Model_Design.md) for all settings and timing.

## Chronological assessment

The first 60 eligible sessions initialize training. Each validation block follows an expanding training prefix. Fold 4 tests the final unchanged artifacts on 25 later sessions. There is no shuffle or cross-day target. The selection rule required at least ten alerts and three hits per development block as well as minimum precision, lift and recall. Neither model yielded a nominee, so no lower threshold was tried after checking the holdout.

| Target | Fold | Fit through | Training positives / N | Test dates | Sessions |
|---|---:|---|---:|---|---:|
| A | 1 | 2026-09-24 | 22 / 15210 | 2026-09-25 to 2026-10-13 | 12 |
| A | 2 | 2026-10-13 | 34 / 18186 | 2026-10-14 to 2026-10-30 | 12 |
| A | 3 | 2026-10-30 | 40 / 21162 | 2026-11-02 to 2026-11-18 | 12 |
| A | 4 | 2026-11-18 | 49 / 24138 | 2026-11-19 to 2026-12-24 | 25 |
| B | 1 | 2026-09-24 | 2079 / 15090 | 2026-09-25 to 2026-10-13 | 12 |
| B | 2 | 2026-10-13 | 2412 / 18042 | 2026-10-14 to 2026-10-30 | 12 |
| B | 3 | 2026-10-30 | 2800 / 20994 | 2026-11-02 to 2026-11-18 | 12 |
| B | 4 | 2026-11-18 | 3211 / 23946 | 2026-11-19 to 2026-12-24 | 25 |

## Final holdout

The maximum observed model scores were 5.44% for A and 41.18% for B. For target B the model ranked positive cases better than the rule by average precision. No requested cutoff converted that ranking into a warning. A comparison at 0.50 follows. The exact grid is in [all fold results](bel_early_1m/folds.csv). Coverage means warnings divided by eligible windows, FPR is false positives divided by actual negatives, and PR-AUC is average precision on the continuous ranking. For the combination, probabilities below the rule gate are ranked at zero. Undefined values are n/a or blank in CSV.

| target | method | threshold | N | Positives | Warnings | Hits | Accuracy | Balanced accuracy | Precision | Recall | F1 | PR-AUC | FPR | Coverage |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| A | rule | 5.0 | 6410 | 22 | 1842 | 14 | 71.357% | 67.510% | 0.760% | 63.636% | 1.502% | 0.983% | 28.616% | 28.736% |
| A | ml | 0.5 | 6410 | 22 | 0 | 0 | 99.657% | 50.000% | n/a | 0.000% | 0.000% | 0.835% | 0.000% | 0.000% |
| A | combined | 0.5 | 6410 | 22 | 0 | 0 | 99.657% | 50.000% | n/a | 0.000% | 0.000% | 1.608% | 0.000% | 0.000% |
| B | rule | 5.0 | 6360 | 778 | 1829 | 251 | 66.903% | 51.996% | 13.723% | 32.262% | 19.256% | 13.356% | 28.269% | 28.758% |
| B | ml | 0.5 | 6360 | 778 | 0 | 0 | 87.767% | 50.000% | n/a | 0.000% | 0.000% | 16.234% | 0.000% | 0.000% |
| B | combined | 0.5 | 6360 | 778 | 0 | 0 | 87.767% | 50.000% | n/a | 0.000% | 0.000% | 14.434% | 0.000% | 0.000% |

## All 61 forward sessions including the final block

| target | method | threshold | N | Positives | Warnings | Hits | Accuracy | Balanced accuracy | Precision | Recall | F1 | PR-AUC | FPR | Coverage |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| A | rule | 5.0 | 15338 | 49 | 4579 | 23 | 70.126% | 58.570% | 0.502% | 46.939% | 0.994% | 0.546% | 29.799% | 29.854% |
| A | ml | 0.5 | 15338 | 49 | 0 | 0 | 99.681% | 50.000% | n/a | 0.000% | 0.000% | 0.467% | 0.000% | 0.000% |
| A | combined | 0.5 | 15338 | 49 | 0 | 0 | 99.681% | 50.000% | n/a | 0.000% | 0.000% | 0.568% | 0.000% | 0.000% |
| B | rule | 5.0 | 15216 | 1910 | 4540 | 636 | 65.970% | 51.979% | 14.009% | 33.298% | 19.721% | 13.684% | 29.340% | 29.837% |
| B | ml | 0.5 | 15216 | 1910 | 0 | 0 | 87.447% | 50.000% | n/a | 0.000% | 0.000% | 15.505% | 0.000% | 0.000% |
| B | combined | 0.5 | 15216 | 1910 | 0 | 0 | 87.447% | 50.000% | n/a | 0.000% | 0.000% | 14.402% | 0.000% | 0.000% |

## Decision time in IST on the final holdout

| target | value | method | N | Positives | Warnings | Hits | Accuracy | Balanced accuracy | Precision | Recall | F1 | PR-AUC | FPR | Coverage |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| A | 12to14 | rule | 3000 | 9 | 905 | 5 | 69.867% | 62.733% | 0.552% | 55.556% | 1.094% | 0.468% | 30.090% | 30.167% |
| A | 12to14 | ml | 3000 | 9 | 0 | 0 | 99.700% | 50.000% | n/a | 0.000% | 0.000% | 1.334% | 0.000% | 0.000% |
| A | 12to14 | combined | 3000 | 9 | 0 | 0 | 99.700% | 50.000% | n/a | 0.000% | 0.000% | 2.854% | 0.000% | 0.000% |
| A | after14 | rule | 2035 | 1 | 552 | 0 | 72.826% | 36.431% | 0.000% | 0.000% | 0.000% | 0.064% | 27.139% | 27.125% |
| A | after14 | ml | 2035 | 1 | 0 | 0 | 99.951% | 50.000% | n/a | 0.000% | 0.000% | 0.136% | 0.000% | 0.000% |
| A | after14 | combined | 2035 | 1 | 0 | 0 | 99.951% | 50.000% | n/a | 0.000% | 0.000% | 0.049% | 0.000% | 0.000% |
| A | before12 | rule | 1375 | 12 | 385 | 9 | 72.436% | 73.707% | 2.338% | 75.000% | 4.534% | 4.206% | 27.586% | 28.000% |
| A | before12 | ml | 1375 | 12 | 0 | 0 | 99.127% | 50.000% | n/a | 0.000% | 0.000% | 1.025% | 0.000% | 0.000% |
| A | before12 | combined | 1375 | 12 | 0 | 0 | 99.127% | 50.000% | n/a | 0.000% | 0.000% | 2.146% | 0.000% | 0.000% |
| B | 12to14 | rule | 3000 | 358 | 905 | 104 | 64.833% | 49.366% | 11.492% | 29.050% | 16.469% | 11.967% | 30.318% | 30.167% |
| B | 12to14 | ml | 3000 | 358 | 0 | 0 | 88.067% | 50.000% | n/a | 0.000% | 0.000% | 13.088% | 0.000% | 0.000% |
| B | 12to14 | combined | 3000 | 358 | 0 | 0 | 88.067% | 50.000% | n/a | 0.000% | 0.000% | 12.515% | 0.000% | 0.000% |
| B | after14 | rule | 1985 | 241 | 539 | 77 | 68.463% | 52.730% | 14.286% | 31.950% | 19.744% | 13.637% | 26.491% | 27.154% |
| B | after14 | ml | 1985 | 241 | 0 | 0 | 87.859% | 50.000% | n/a | 0.000% | 0.000% | 22.607% | 0.000% | 0.000% |
| B | after14 | combined | 1985 | 241 | 0 | 0 | 87.859% | 50.000% | n/a | 0.000% | 0.000% | 17.454% | 0.000% | 0.000% |
| B | before12 | rule | 1375 | 179 | 385 | 70 | 69.164% | 56.384% | 18.182% | 39.106% | 24.823% | 16.642% | 26.338% | 28.000% |
| B | before12 | ml | 1375 | 179 | 0 | 0 | 86.982% | 50.000% | n/a | 0.000% | 0.000% | 18.996% | 0.000% | 0.000% |
| B | before12 | combined | 1375 | 179 | 0 | 0 | 86.982% | 50.000% | n/a | 0.000% | 0.000% | 15.854% | 0.000% | 0.000% |

## Market regime on the final holdout

| target | value | method | N | Positives | Warnings | Hits | Accuracy | Balanced accuracy | Precision | Recall | F1 | PR-AUC | FPR | Coverage |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| A | mixed | rule | 10 | 0 | 0 | 0 | 100.000% | n/a | n/a | n/a | n/a | n/a | 0.000% | 0.000% |
| A | mixed | ml | 10 | 0 | 0 | 0 | 100.000% | n/a | n/a | n/a | n/a | n/a | 0.000% | 0.000% |
| A | mixed | combined | 10 | 0 | 0 | 0 | 100.000% | n/a | n/a | n/a | n/a | n/a | 0.000% | 0.000% |
| A | negative | rule | 3250 | 5 | 1304 | 5 | 60.031% | 79.985% | 0.383% | 100.000% | 0.764% | 0.325% | 40.031% | 40.123% |
| A | negative | ml | 3250 | 5 | 0 | 0 | 99.846% | 50.000% | n/a | 0.000% | 0.000% | 1.231% | 0.000% | 0.000% |
| A | negative | combined | 3250 | 5 | 0 | 0 | 99.846% | 50.000% | n/a | 0.000% | 0.000% | 3.052% | 0.000% | 0.000% |
| A | positive | rule | 3150 | 17 | 538 | 9 | 82.952% | 68.028% | 1.673% | 52.941% | 3.243% | 3.312% | 16.885% | 17.079% |
| A | positive | ml | 3150 | 17 | 0 | 0 | 99.460% | 50.000% | n/a | 0.000% | 0.000% | 1.540% | 0.000% | 0.000% |
| A | positive | combined | 3150 | 17 | 0 | 0 | 99.460% | 50.000% | n/a | 0.000% | 0.000% | 3.031% | 0.000% | 0.000% |
| B | mixed | rule | 10 | 0 | 0 | 0 | 100.000% | n/a | n/a | n/a | n/a | n/a | 0.000% | 0.000% |
| B | mixed | ml | 10 | 0 | 0 | 0 | 100.000% | n/a | n/a | n/a | n/a | n/a | 0.000% | 0.000% |
| B | mixed | combined | 10 | 0 | 0 | 0 | 100.000% | n/a | n/a | n/a | n/a | n/a | 0.000% | 0.000% |
| B | negative | rule | 3230 | 383 | 1298 | 171 | 58.545% | 52.531% | 13.174% | 44.648% | 20.345% | 13.312% | 39.586% | 40.186% |
| B | negative | ml | 3230 | 383 | 0 | 0 | 88.142% | 50.000% | n/a | 0.000% | 0.000% | 17.436% | 0.000% | 0.000% |
| B | negative | combined | 3230 | 383 | 0 | 0 | 88.142% | 50.000% | n/a | 0.000% | 0.000% | 15.440% | 0.000% | 0.000% |
| B | positive | rule | 3120 | 395 | 531 | 80 | 75.449% | 51.851% | 15.066% | 20.253% | 17.279% | 14.291% | 16.550% | 17.019% |
| B | positive | ml | 3120 | 395 | 0 | 0 | 87.340% | 50.000% | n/a | 0.000% | 0.000% | 15.448% | 0.000% | 0.000% |
| B | positive | combined | 3120 | 395 | 0 | 0 | 87.340% | 50.000% | n/a | 0.000% | 0.000% | 13.864% | 0.000% | 0.000% |

## Session detail

[Per-session, time and regime metrics](bel_early_1m/groups.csv) cover both labels and every requested threshold. Filter dimension to day for per-session results, period for time bands, regime for market state or target for aggregate totals. The split all_forward includes holdout, so do not sum both splits. The daily, period and regime counts of observations, positives, warnings and hits reconcile to the totals. Time bands are before 12:00, 12:00 to 13:59, and from 14:00 IST. The index majority uses only the completed five-minute context.

## Artifacts and endpoint verification

Both final boosters are in NiftyLightGBM_App/models/bel_early_1m_v1. The [manifest](bel_early_1m/manifest.json) records schema, labels, training cutoff and gates.

- A.txt SHA-256 `c7b3c449731a6de98495a45a9a7a22f2279fc3b4b5d78235dfa41be13de8cc88`
- B.txt SHA-256 `d7c8c78b45387b853839dfb0e3672bdbb5f5c33ffd90f46b9a0ca9bb1fa58fff`

On December 24, 2026 at 14:00 IST the .NET endpoint returned HTTP 200 for each target. The last completed minute started at 08:29 UTC. Rule score 6. A returned 0.004605989390163408, B returned 0.13431765017140784. Both matched the saved forward predictions exactly, with valid data quality, null selected threshold and NO_TRADE. An in-training cutoff and a pre-warm-up cutoff returned 422.

The .NET solution built with zero warnings and errors. All 110 .NET tests and 415 Python tests passed, with 163 Python subtests. The dashboard was unchanged. SHA-256 verification confirmed preservation of the existing BEL models, NIFTY V1 model, original CSV and 75-feature schema. The experiment involved no orders, schema changes or model replacement.
