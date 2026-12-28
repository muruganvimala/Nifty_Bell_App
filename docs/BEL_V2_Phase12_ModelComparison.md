# BEL V2 Phase 12 - Model comparison

All data are research observations. A target's nominee maximizes mean AP lift over the training prior on folds 1 and 2 only. This table uses fold 3 exclusively. Within each family the first row uses the strongest **earlier-fold lift** among the 5-minute definitions or 15-minute direction. Additional movement and expansion definitions show target sensitivity. Never rank different prevalence populations by raw AP alone. A dash denotes an undefined or inapplicable metric.

| Task | Early-fold nominee | N | Base rate | AP | Precision | Recall | F1 | Calls | Hit / events |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| FALL_excursion_pct_5 | CAT-Cr-plain | 6920 | 0.020 | 0.076 | - | 0.000 | 0.000 | 0 | 0 / 52 |
| RISE_close_pct_5 | LR-Cr-plain | 6920 | 0.018 | 0.036 | 0.000 | 0.000 | 0.000 | 4 | 0 / 51 |
| VOLATILITY_EXPANSION_range_pct_5 | CAT-C-plain | 6920 | 0.104 | 0.251 | 0.200 | 0.003 | 0.005 | 10 | 2 / 138 |
| base_5 | LR-Cr-plain | 2916 | 0.612 | 0.708 | 0.666 | 0.895 | 0.764 | 2400 | 80 / 84 |
| bear_Atr_5 | CAT-C-plain | 192 | 0.099 | 0.355 | - | 0.000 | 0.000 | 0 | 0 / 19 |
| bull_Atr_5 | LR-Cr-plain | 198 | 0.066 | 0.076 | 0.000 | 0.000 | 0.000 | 1 | 0 / 13 |
| direction15 | CAT-C-plain | 6700 | 0.333 | 0.369 | 0.398 | 0.343 | 0.225 | - | - / - |
| failure_5 | CAT-Cr-plain | 2916 | 0.098 | 0.284 | - | 0.000 | 0.000 | 0 | 0 / 63 |
| recovery_5 | CAT-C-plain | 2916 | 0.017 | 0.033 | - | 0.000 | 0.000 | 0 | 0 / 15 |
| RISE_excursion_pct_5 | LGB-noTraps-plain | 6920 | 0.043 | 0.081 | - | 0.000 | 0.000 | 0 | 0 / 85 |
| FALL_excursion_atr_5 | LR-Cr-plain | 6920 | 0.119 | 0.177 | 0.250 | 0.004 | 0.007 | 12 | 2 / 227 |
| RISE_excursion_atr_5 | XGB-Cr-plain | 6920 | 0.154 | 0.191 | - | 0.000 | 0.000 | 0 | 0 / 260 |
| VOLATILITY_EXPANSION_range_atr_5 | LR-Cr-plain | 6920 | 0.440 | 0.539 | 0.571 | 0.252 | 0.349 | 1344 | 167 / 309 |

Direction uses macro one-vs-rest AP and macro precision, recall and F1, with argmax classification. The displayed direction reference is mean one-vs-rest prevalence. Per-class support is in direction.csv. Binary warnings use 0.50 for comparison only. No threshold was tuned.

## Matched frozen baselines

| Task | Estimator | N | AP | Brier | Precision | Recall |
| --- | --- | --- | --- | --- | --- | --- |
| direction15 | frozen | 1267 | 0.349 | 0.671 | 0.343 | 0.337 |
| direction15 | prior | 1267 | 0.340 | 0.662 | 0.122 | 0.333 |
| direction15 | rule | 1267 | 0.326 | 1.405 | 0.301 | 0.310 |
| direction15 | CAT-C-plain | 1267 | 0.365 | 0.663 | 0.351 | 0.342 |
| FALL_close_pct_3 | frozen | 6410 | 0.008 | 0.003 | - | 0.000 |
| FALL_close_pct_3 | prior | 6410 | 0.004 | 0.003 | - | 0.000 |
| FALL_close_pct_3 | LGB-B-plain | 6410 | 0.011 | 0.003 | - | 0.000 |
| FALL_close_pct_3 | rule | 6410 | 0.005 | 0.436 | 0.006 | 0.727 |
| FALL_excursion_pct_15 | frozen | 1267 | 0.116 | 0.233 | 0.106 | 0.577 |
| FALL_excursion_pct_15 | prior | 1267 | 0.087 | 0.076 | - | 0.000 |
| FALL_excursion_pct_15 | CAT-C-plain | 1267 | 0.137 | 0.075 | - | 0.000 |
| FALL_excursion_pct_15 | rule | 1267 | 0.088 | 0.445 | 0.094 | 0.510 |

Only overlapping post-training timestamps with matching outcomes are scored. Frozen 5m inputs shift from bar start to completion. The minute Target A strict boundary matched all common labels here. Target B uses current ATR. Its outcomes differed on 55 of 6,360 matched rows versus R01 prior ATR, so no direct score comparison is valid. The original early model uses a different input contract.

## Pooled OOF comparisons

| Variant | Median AP / prior AP | Above prior / 69 |
| --- | --- | --- |
| CAT-C-plain | 1.375 | 69 |
| CAT-Cr-plain | 1.447 | 69 |
| LGB-A-plain | 1.389 | 68 |
| LGB-Ar-plain | 1.404 | 69 |
| LGB-B-plain | 1.379 | 69 |
| LGB-Br-plain | 1.424 | 69 |
| LGB-C-plain | 1.367 | 68 |
| LGB-Cr-class | 1.401 | 68 |
| LGB-Cr-event | 1.420 | 69 |
| LGB-Cr-plain | 1.425 | 69 |
| LGB-Cr-stop | 1.380 | 68 |
| LGB-F-plain | 1.368 | 69 |
| LGB-Fr-plain | 1.430 | 69 |
| LGB-noMovement-plain | 1.438 | 69 |
| LGB-noRecovery-plain | 1.415 | 69 |
| LGB-noRegime-plain | 1.408 | 69 |
| LGB-noTraps-plain | 1.442 | 69 |
| LR-C-plain | 1.481 | 69 |
| LR-Cr-plain | 1.479 | 69 |
| XGB-C-plain | 1.410 | 67 |
| XGB-Cr-plain | 1.413 | 67 |
| rule | 1.056 | 64 |

Ratios are descriptive across 69 definitions, which share sessions and often overlapping outcomes. The prior changes with each fold. Fold-level constant-prior AP equals within-fold prevalence. Rule baselines use deterministic calls. Denominators are identical within each comparison. Blends meeting the early-fold gate ran on 39 targets in fold 3.

## Feature contribution

| Change | Median AP delta | Positive / 69 |
| --- | --- | --- |
| market | +0.00001 | 35 |
| events | +0.00033 | 37 |
| diagnostics | -0.00021 | 28 |
| regime | -0.00015 | 29 |
| recovery | +0.00011 | 39 |
| movement | +0.00000 | 27 |
| traps | -0.00004 | 27 |
| reduction | +0.00067 | 41 |

Positive delta means the added group improved pooled LightGBM AP. Reduction compares Cr minus C. Events adds all of C to B. Individual exclusions remove one group from Cr. These deltas are descriptive and subject to redundancy. Top mean absolute raw-margin TreeSHAP fields by number of targets led were {'atr': 31, 'open': 18, 'rebound': 8, 'r5': 2, 'supportDistance': 2, 'resistanceDistance': 2}. Gain and mean absolute contributions are in effects.parquet. Explanations use a deterministic stride over held rows for the reduced F LightGBM. Encoded columns are aggregated to their parent field.

The strongest binary univariate association was vwapSlope on bull_Percent_3, polarity-adjusted ROC-AUC 0.9078. This maximum was selected after many comparisons. Check small cohorts and contemporaneous state overlap before interpreting it. No future target fields or group identifiers are included in model matrices.

## Interpretation and artifacts

Minute scores use eligible decisions or breach observations. Positive movement windows that overlap or touch count once per event. Direction uses contiguous true-class runs. Recovery, base and traps use their event IDs. One positive call anywhere in a positive group counts once. False calls within a horizon of the preceding false call are merged. This can understate repeated false alarms. lead.csv also reports a causal, non-overlapping alert cooldown. False alerts per session use dates with eligible labels. Event precision and recall intervals are 95% percentiles from 400 resamples of those sessions. Sparse cases can have uninformative bounds.

medianMinutesToTarget uses the first successful anchor to first excursion/range hit or to terminal label maturity. lead.csv separately measures nominee time to first future barrier touch for successful binary events. Base formation always needs the entire horizon. Neither quantity demonstrates warning before the move began. Selective cuts are diagnostics only.

Under models/bel_v2_experiments/WF01R/summary, metrics.csv includes all folds, pooled and matched scores. slices.parquet covers regime, time and fold. selective.parquet gives coverage curves. screened.csv records every nominee and hash. primary.csv records the family selections. hashes.csv and reload.csv record bundle integrity and offline scoring. These files are local and ignored by the existing model-directory Git policy.
