# BEL V3 Phase 5A — Focused LightGBM baselines

**2026-12-29 | OFFLINE_VERIFIED | RESEARCH_ONLY | NO_TRADE**

## Release and experimental methodology

The isolated release `D:\Personal\Project_tut\NiftyLightGBM_App\models\bel_v3_experiments\LGB-R02-01` contains 29 completed targets and 551 serialized LightGBM models (522 development-fold models and 29 frozen final nominees). It includes the original 15-minute three-class direction target, percentage fall/rise excursions at 3/5/10 minutes, the 3-minute close-return fall target for legacy comparison, recovery/base/failed recovery at 3/5/10/15 minutes, percentage bull/bear traps at 3/5/10 minutes and 2x prior-ATR volatility expansion at 3/5/10 minutes. All use existing R02 target definitions. Fall/rise percentage thresholds are 0.3%; direction retains the original mapping DOWN=0, SIDEWAYS=1, UP=2. Recovery and trap labels remain conditional on an active preceding-decline or observed-breach episode, respectively.

- R02 has 237,950 feature rows across 739 eligible dates and 107 ordered schema columns. A/B/C contain 48/55/72 candidate columns. The entire model comparison uses the common C-eligible cohort (218,660 before target-specific outcome filtering), so additional feature availability cannot change the evaluation population. This limits the results to C-eligible conditions. All 29 unavailable schema fields were excluded, including the advanced depth, OFI, liquidity and derivatives fields. Each target and horizon uses its actual completed, contiguous outcome windows.
- Three expanding development folds cover July–December 2024, January–June 2025 and July–December 2025 with full-session embargoes and no cross-session target windows. Trap samples use the R02 overlap-purged flag. The splitter verifies chronological separation and disjoint positive event groups. Feature order and retained fields come from R02 fold-specific training-only selection, with target-cohort constants removed. The existing encoder fits category levels and numerical fill/scaling on training only, preserving explicit missingness indicators for undefined optional inputs.
- A bounded inner chronological search on the first fold's training history compares depth 3/leaves 8/L2 4/minimum child 30 against depth 4/leaves 16/L2 12/minimum child 60, each with plain and class-balanced weights. Maximum 40 boosting iterations, early stopping after five rounds, fixed seed 29, two LightGBM threads per model and four training workers. If an inner partition lacks a class, a fixed conservative fallback is recorded. The selected configuration and iteration count for each weighting mode are reused in the outer folds. Results of all inner trials are retained.
- Each of A/B/C has both plain and balanced-weight models in each development fold. The nominee is chosen by mean development-fold average precision (macro AP for direction). Final nominee refit uses development data through December 30, 2025, with December 31 embargo. January–March 2026 tuning, April–June 2026 calibration and July–December 2026 historical comparison are separately scored using that frozen development fit. No 2026 partition feeds model selection, threshold selection or calibration fitting.
- Baselines use the corresponding training-period class prior, its majority-class decision (argmax for direction), and deterministic rule scores derived from existing causal features: return-based direction/recovery, movement scores, compression, wick/close-position trap evidence and range expansion. Rule scores are binary or one-hot rankings. Baseline and model AP use identical target/sample populations for each fold. These simple rule baselines are not a replication of every production detector's state machine.
- All binary decision metrics are descriptive at the fixed 0.50 probability cutoff; multiclass decisions use argmax. This is an evaluation convention and does not qualify or activate a threshold. Event metrics group positive episodes and combine nearby false warnings by horizon, separately from minute metrics. Precision/recall intervals use 400 session-bootstrap replicates. Per-class direction metrics, per-session, regime/trend and time-of-day metrics are included in the machine-readable files. A lead to a future target touch can occur after an initial price movement, so a separate onset diagnostic is retained.

## Development comparison

Pooled development OOF AP averaged equally across the 29 targets (direction uses macro AP):

| Profile | Plain | Class-weighted | Targets with weighted AP above plain |
|---|---:|---:|---:|
| A | 0.3177 | 0.3167 | 14/29 |
| B | 0.3174 | 0.3148 | 10/29 |
| C | 0.3211 | 0.3201 | 10/29 |

The development-fold selection nominated C for 17 targets, A for seven and B for five. Seventeen nominees are unweighted and twelve are class weighted. C provides a small average advantage. Class weighting has mixed effects, and rare-event ranking does not necessarily translate into useful warnings at 0.50. Nominees exceed the simple rule baseline AP on all 29 pooled development targets and all 29 historical comparison targets. This measures ranking against the specified rule baselines, with no guarantee of event-level usefulness.

Strongest pooled development AP lift over the pooled training-prior baseline includes fall close 3m (0.0980 vs 0.0148), recovery 3m (0.1344 vs 0.0213), fall excursion 3m (0.2055 vs 0.0338), rise excursion 3m (0.1972 vs 0.0400), recovery 5m (0.1517 vs 0.0413), failure 3m (0.2645 vs 0.0790) and fall excursion 5m (0.2274 vs 0.0698). The pooled prior can vary by fold, so its pooled AP may differ from constant-score prevalence. Per-fold results record the exact comparison.

## Frozen 2026 historical comparison

All 123 comparison sessions are previously inspected research data. The selected examples below cover each target family and use the frozen development nominees. AP is average precision (PR-AUC summary); ROC-AUC, accuracy, balanced accuracy, macro F1, Brier and log loss for every scope are stored in `metrics.csv`.

| Target | Nominee | Rows | Positives | AP (prior AP) | ROC-AUC | Minute precision | Minute recall | Coverage |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Direction 15m | A-class | 34,028 | 3 classes | .3747 (.3333) | .5547 | .3912 macro | .3711 macro | All rows |
| Fall excursion 5m | B-class | 35,171 | 608 | .0530 (.0173) | .7377 | 7.65% | 16.78% | 3.79% |
| Rise excursion 5m | B-plain | 35,171 | 1,045 | .0642 (.0297) | .6697 | — | 0% | 0% |
| Recovery 5m | C-plain | 15,317 | 191 | .0362 (.0125) | .6850 | — | 0% | 0% |
| Base 3m | C-class | 15,418 | 11,684 | .8817 (.7578*) | .7407 | 85.95% | 75.45% | 66.53% |
| Base 5m | C-plain | 15,317 | 9,367 | .7531 (.6115) | .6980 | 69.56% | 86.82% | 76.32% |
| Failed recovery 5m | C-class | 15,317 | 1,453 | .2751 (.0949) | .8221 | 20.60% | 84.51% | 38.92% |
| Bull trap 3m | A-class | 906 | 29 | .2230 (.0320) | .8452 | 19.05% | 55.17% | 9.27% |
| Bull trap 5m | A-plain | 854 | 61 | .1505 (.0714) | .7008 | — | 0% | 0% |
| Bear trap 5m | B-plain | 814 | 61 | .2085 (.0749) | .7573 | — | 0% | 0% |
| ATR expansion 5m | C-plain | 35,171 | 15,639 | .5507 (.4447) | .6061 | 57.07% | 33.91% | 26.42% |

\* Base 3m prior is rounded from the observed comparison prevalence. A dash indicates undefined precision because no positive decisions were emitted. Direction accuracy is 32.94%, balanced accuracy 37.11%, macro F1 0.2774. Actual DOWN/SIDEWAYS/UP counts are 12,851 / 9,327 / 11,850; corresponding recalls are 17.54% / 85.58% / 8.20%. The model is biased strongly toward SIDEWAYS. The temporal shift is material: fall 5m AP falls from .2274 development OOF to .0530 comparison; positive prevalence is only 1.73% in comparison.

### Distinct events, uncertainty and warning timeliness

| Target | Warnings (minutes) | Detected / true events | Event precision (95% CI) | Event recall (95% CI) | False alerts/session |
|---|---:|---:|---:|---:|---:|
| Fall 5m | 1,333 | 49/253 | 23.44% (17.51–28.00) | 19.37% (13.17–25.00) | 1.30 |
| Recovery 3m | 428 | 9/48 | 10.98% (3.45–17.87) | 18.75% (5.12–32.67) | 0.59 |
| Recovery 15m | 1,732 | 34/136 | 23.45% (18.75–27.89) | 25.00% (17.56–32.84) | 0.90 |
| Base 3m | 10,257 | 428/491 | 39.34% (37.80–40.86) | 87.17% (84.28–89.84) | 5.37 |
| Base 5m | 11,690 | 414/451 | 34.33% (33.33–35.50) | 91.80% (89.13–93.95) | 6.44 |
| Failed recovery 5m | 5,961 | 312/340 | 29.57% (27.78–31.57) | 91.76% (88.61–94.61) | 6.04 |
| Bull trap 3m | 84 | 16/29 | 19.05% (10.11–27.28) | 55.17% (37.48–72.23) | 0.55 |
| ATR expansion 5m | 9,292 | 1,097/1,655 | 37.34% (36.37–38.31) | 66.28% (63.49–68.79) | 14.97 |

The 112-row [advance-warning diagnostics](BEL_V3_Phase05A_AdvanceWarnings.csv) distinguish actual onset from time remaining to a future threshold touch. Fall 5m detects 49 events, with a median four minutes to the future touch, but only 20 are before the directional onset and 29 are at/after it. Median lead to onset is zero minutes. Fall 3m and fall 10m yield no warnings at the fixed cutoff. Rise 10m detects one event nine minutes before onset, an inadequate sample for confidence. Recovery 15m includes 10 already-confirmed recovery states among its 34 detected events, so the 14-minute median future-target lead is conditional. Base 3m includes 152 already-confirmed bases among 428 detected events. Trap metrics predict terminal outcomes after an observed breach. ATR expansion 5m has a four-minute median future range-touch lead and provides no directional onset measurement. These distinctions prevent interpreting warning or confirmation counts as reliably predicting a new move in advance.

## Matched legacy comparisons

WF01R `LGB-Cr-plain` saved OOF scores were joined by decision timestamp and exact target label. All 29 targets have matched results; R02 nominees have higher AP on 25. The frozen V1 direction and early 3-minute fall models were also evaluated on exact matching post-training rows. These are matched inspected populations, subject to selection/feature/label differences and historical research contamination. The comparisons cannot establish independent improvement.

| Target | Matched legacy | Rows | Legacy AP | R02 AP |
|---|---|---:|---:|---:|
| Direction 15m | V2 | 17,036 | .3561 | .3692 |
| Direction 15m | V1 | 1,178 | .3483 | .3541 |
| Fall excursion 5m | V2 | 17,622 | .0420 | .0558 |
| Fall close 3m | V2 | 17,742 | .0059 | .0107 |
| Fall close 3m | V1 | 5,964 | .0084 | .0175 |
| Base 5m | V2 | 7,823 | .7440 | .7464 |
| ATR expansion 5m | V2 | 17,622 | .5358 | .5374 |

All matched results and coverage limitations are included in each target's `legacy_comparison.json` and the combined metrics. No legacy model was trained or altered.

## Artifacts and reproducibility

New Python files:

- `src/bel_v2/experiments/focused.py` — focused training, fold evaluation, matched baselines and release packaging; reuses the existing estimator, preprocessing, metrics and target utilities.
- `src/bel_v2/experiments/focused_diagnostics.py` — saved-score onset and state diagnostics.
- `tests/test_bel_v3_focused.py` — target-grid, split/embargo, training-only encoding, deterministic inference and event-metric regression coverage.

Release directory files include `config.json`, `candidates.json`, `metrics.csv`, `manifest.json`, `manifest.sha256`; each target directory contains `inner-search.json`, `models.json`, `complete.json`, `legacy_comparison.json`, `slices.csv`, `metrics.csv`, three OOF prediction Parquets, `frozen-2026-predictions.parquet` and 19 model bundles. `models.json` provides ordered retained names, encoded feature owners, order hash, parameters, seed, class counts, training/validation ranges, training timestamp, model file hash and reload result. The supplemental `models/bel_v3_experiments/LGB-R02-01-selected-summary.csv` indexes selected metrics outside the immutable release directory. The actual training output is in `BEL_V3_Phase05A_Training.log` and `.err.log`.

Protect release `LGB-R02-01` as a historical research artifact. The bounded command used from the Python project is `.\.venv\Scripts\python.exe -B -m src.bel_v2.experiments.focused --release LGB-R02-01 --workers 4`. The script verifies R02 and the existing release configuration before starting and skips completed targets.

## Verification and integrity

- All 29 tasks completed. All 551 saved model bundles were reloaded and matched their original inference at absolute tolerance 1e-12 during training. Final independent verification checked every release file hash (844 files), the 22 R02 artifact hashes and 748 original source hashes, and deterministic repeated inference for all 29 finalists against sampled saved 2026 probabilities. Maximum stored float32 probability difference was `2.9772217913226484e-08`.
- Targeted Python tests: 9 passed, 3 deselected. Relevant Python regression tests: 58 passed, 5 deselected. The selection excluded CAT, XGB and LR training cases (`-k 'not CAT and not XGB and not LR'`). No failures in either selected run. LightGBM emitted evaluation-set deprecation warnings; training and verification completed. The complete all-algorithm Python suite was outside this focused phase. .NET/Angular source and APIs were unchanged.
- Before/after SQL content hash matched, and all table counts remained unchanged: MarketCandles 498,296; MarketCollectionStatuses 6; MarketLiveCollectorStatuses 1; PredictionHistory 12; BelPaperSignals 0; EF migration rows 6.

| Evidence | SHA-256 |
|---|---|
| R02 manifest | `1a5f59d1fa15b12aa5c9e05861066d123c36300925fa5a089c4ebbd9fce52f98` |
| R02 ordered feature schema | `af869604c5a59279ddabf0932aeccfbe92f39a7746be2de24b006871fba3efa9` |
| New release manifest | `cb328eb0e6f12ed5c898fedd75b09a1ecc98250b717a6eb3a7ab2640ccd0724c` |
| SQL candle content snapshot (before/after) | `61e04d6c2250795143b4eddaf71afc92aa698c07e30058967f3931d0a83782a3` |
| Protected prior data tree, 183 files | `81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4` |
| Protected prior models tree, 10,143 files | `add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c` |

The protected trees exclude the new R02/source snapshot and isolated V3 release respectively; R02 is separately hash-verified. R01, R02, WF01R, CAL01 and existing NIFTY/BEL serving artifacts remain unchanged. No provider requests, migrations, broker orders, calibration fitting, deployment or other algorithm training occurred.

## Conclusion and Phase 5B readiness

Base formation, failed recovery, 3-minute bull-trap and ATR expansion merit continued research as ranking candidates. Fall/rise and recovery show some ranking lift but severe degradation across periods and inadequate warning precision. A high minute precision for base formation is accompanied by substantially lower distinct-event precision, repeated false alarms, already-confirmed states and high prevalence. Direction performance is weak. Unavailable advanced inputs, C-cohort selection effects, publication-time proxies, corporate-action uncertainty, rare-event prevalence changes and previously inspected comparison sessions limit inference about future sessions. No candidate is qualified for production or paper-trading activation from this phase. Preserve `NO_TRADE` and `RESEARCH_ONLY`. Phase 5B can reuse frozen artifacts and compare further algorithms only under separate authorization. Independent prospective data and eventual calibration/qualification remain required. Phase 5B has not started.
