# BEL V3 Phase 5D — Calibration and selective prediction

**2026-12-29 | OFFLINE_VERIFIED | RESEARCH_ONLY | NO_TRADE | MODEL_QUALIFICATION_PENDING**

## Frozen classifiers and chronological design

The isolated release `D:\Personal\Project_tut\NiftyLightGBM_App\models\bel_v3_experiments\SEL-R02-01` uses exactly the five `OPT-R02-01/shortlist.json` LightGBM classifiers. No classifier was trained or refitted for this release. The same model, preprocessing, ordered features and class mapping produce the raw probabilities on every partition. Rescoring the whole tuning cohort matched saved Phase 5C predictions within 1e-7; all calibration and historical comparison rows passed the frozen preprocessing category and required-feature contracts. R02 historical availability remains a candle-close proxy.

The reserved 60 calibration sessions are divided before fitting or threshold selection, with full-session embargoes and disjoint positive event groups. All outcomes mature within their existing valid session windows.

| Role | Dates | Sessions |
|---|---|---:|
| Calibrator fitting | Apr 1–May 7, 2026 | 24 |
| Embargo | May 8 | 1 |
| Calibration method selection | May 11–Jun 1 | 15 |
| Embargo | Jun 2 | 1 |
| Threshold selection | Jun 3–Jun 30 | 19 |
| Frozen historical comparison | Jul 1–Dec 28 | 123 |

No method or operating threshold was selected using the historical comparison scores. The entire five-plan set was written and hashed before scoring the historical comparison (see training log `FREEZE` before `COMPARED`). The calibration fitter is the existing CAL01 implementation: raw, temperature scaling, monotonic sigmoid (Platt) and isotonic regression, with its minimum sample and event support requirements. No causal cross-fitting fallback was necessary for four candidates. Bull trap has only five fitting positives (five distinct events), below CAL01's ten-event fitting minimum; only raw probabilities are retained. Isotonic requires at least 40 distinct events per class and 400 rows. The calibrator selection rule requires both raw-minus-calibrated Brier and log-loss improvements to have positive lower 95% session-bootstrap bounds on the separate method-selection block, with ECE no worse than raw; rank eligible methods by Brier then log loss. Otherwise retain raw. Bootstrap uses 1,000 session resamples. These are research intervals, without multiple-testing adjustment.

| Target | Fit rows / positive events | Method-selection rows / events | Threshold rows / events |
|---|---:|---:|---:|
| Base 3m | 3,233 / 103 | 1,829 / 61 | 2,653 / 85 |
| ATR expansion 5m | 7,105 / 333 | 4,435 / 203 | 5,581 / 252 |
| Fall 5m | 7,105 / 91 | 4,435 / 48 | 5,581 / 54 |
| Failed recovery 5m | 3,205 / 64 | 1,815 / 42 | 2,637 / 53 |
| Bull trap 3m | 194 / 5 | 119 / 10 | 144 / 6 |

## Probability calibration results

Method-selection scores (lower is better). Calibration selection uses only this block and fitting uses the earlier block. Positive Brier/log-loss gain lower bounds for selected sigmoid are .02974/.07350 (base), .05568/.19908 (fall), .08151/.20337 (failed recovery). Expansion's raw probabilities have the best reliable performance; bull trap lacks fit event support.

| Target | Method | Brier | Log loss | ECE |
|---|---|---:|---:|---:|
| Base 3m | Raw | .1799 | .5459 | .1934 |
| | Temperature | .1734 | .5305 | .1664 |
| | **Sigmoid** | .1414 | .4484 | .0209 |
| | Isotonic | .1427 | .4694 | .0294 |
| ATR expansion 5m | **Raw** | .2364 | .6651 | .0126 |
| | Temperature | .2364 | .6652 | .0137 |
| | Sigmoid | .2365 | .6653 | .0164 |
| | Isotonic | .2366 | .6797 | .0171 |
| Fall 5m | Raw | .1073 | .3720 | .2487 |
| | Temperature | .0834 | .2827 | .1194 |
| | **Sigmoid** | .0314 | .1336 | .0080 |
| | Isotonic | .0319 | .1365 | .0055 |
| Failed recovery 5m | Raw | .1752 | .5007 | .2623 |
| | Temperature | .1737 | .5005 | .2668 |
| | **Sigmoid** | .0791 | .2631 | .0180 |
| | Isotonic | .0792 | .2638 | .0188 |
| Bull trap 3m | **Raw only** | .1272 | .4059 | .1908 |

Selected maps lower the class-weighted scores for rare outcomes and correct base's probability underestimation. They are estimated from the exact frozen classifier, with no cross-model OOF distribution mismatch. Brier/log loss/ECE on the subsequent threshold-selection block are base .1453/.4580/.0221, expansion .2381/.6686/.0295, fall .0284/.1282/.0083, failure .0731/.2468/.0116, trap .0973/.3329/.1987. The 68 rows of `calibration.csv` include all feasible methods across fit, method-selection, threshold and later comparison. `reliability.csv` contains 497 fixed ten-bin reliability records with actual sample counts, predicted/observed fractions. `calibration-regimes.csv` contains 1,152 chronological and trend/volatility/structure metric rows. These assess stability without tuning in later partitions.

`distributions.csv` records raw range, quantiles, prevalence and two-sample KS statistic (descriptive). Fall raw mean shifts from .3084 fit to .2333 threshold and .2112 later comparison, with KS .2759/.3707 and 3.80%/5.58% outside fitting raw range. Base KS .0321/.0950, expansion .1092/.1147, failure .0381/.0460 and bull trap .1408/.1697. Distribution drift is particularly significant for fall, with prevalence dropping from 3.63% fit to 1.73% later comparison. All calibrators produce valid probabilities, but prospective drift/freshness monitoring remains necessary. Improved calibration loss is not evidence of directional forecasting improvement.

## Selective prediction and qualification

The exact CAL01 policy was reused. Minimum 15 represented sessions, 10 active signal sessions, 50 minute alerts, 30 distinct true events, 20 detected events, minute and event recall >=20%, coverage >=1%, false alerts <=1/session, and both minute and event precision lower 95% bounds >= the objective (70%, 80% or 90%). Evaluation uses session-block intervals (1,000 replicates). The existing cooldown emits at most one alert within each horizon, requiring a new emission strictly later than last emission plus horizon; correctly emitted repeated positive windows count once per distinct event. False emissions are counted after this same cooldown. Minute alerts/coverage are before cooldown; the distinct-event metrics are after cooldown. The three supported CAL01 gates are probability, class margin and complete available subset. Agreement requires a second model and was inapplicable because no peer classifier was authorized for these five frozen plans. Eighteen cutoffs .10 through .95 by .05 yield 270 gate/threshold combinations. Threshold grid evaluation uses the 19-session designated threshold-selection block only.

**Zero of 270 combinations meet the support gates, and zero qualify at 70%, 80% or 90%.** Expansion at .75 is the sole distinct threshold setting with sufficient lower precision bounds for 80% and at least 50 alerts, but minute recall 2.26% and event recall 13.89% fail the unchanged recall gate (67 alerts, 35 of 252 events, 1.20% coverage). At .80, 28 alerts, 18 detected events, .50% coverage, .98% minute recall and 7.14% event recall fail support. All three gates generate the same calls at these two cutoffs, producing six redundant rows with both precision floors >=70%/80%; none reaches 90%. A tiny high-precision sample is insufficient. Bull trap has six distinct threshold-selection events, below the minimum 30. The existing CAL01 `choose` function retains the strongest **diagnostic** plan for each target even when support fails. These are not qualified operating thresholds.

| Target | Frozen method / diagnostic cut | Minute precision / recall | Coverage | Events hit/total | Distinct precision (95% CI) | Event recall (95% CI) | False/session |
|---|---|---|---:|---|---|---|---:|
| Base 3m | Sigmoid / .70 | 85.53% / 85.74% | 77.08% | 82/85 | 48.81% (44.26–54.72) | 96.47% (93.14–100) | 4.53 |
| ATR expansion 5m | Raw / .40 | 52.57% / 79.86% | 72.16% | 207/252 | 32.70% (30.29–35.82) | 82.14% (77.31–87.19) | 22.42 |
| Fall 5m | Sigmoid / .10 | 16.81% / 11.45% | 2.02% | 6/54 | 20.00% (9.37–33.33) | 11.11% (3.50–18.33) | 1.26 |
| Failed recovery 5m | Sigmoid / .20 | 29.09% / 50.00% | 15.78% | 32/53 | 22.22% (16.43–27.66) | 60.38% (45.83–74.61) | 5.89 |
| Bull trap 3m | Raw / .30 | 12.20% / 83.33% | 28.47% | 5/6 | 12.20% (3.12–24.32) | 83.33% (50–100) | 1.89 |

All selected gates are `probability`. Alerts and abstained minutes are recorded in `thresholds.csv` for all tested candidates. All five have qualification tier 0. Candidate .10 for fall is evaluated as a calibrated score and is retained for research because stricter cutoffs provide even less coverage; it grants no trading permission. Base's minute precision exceeds 80% while its distinct-event precision is below 50%, and false alarms exceed the policy. These cannot support precision claims beyond their actual populations.

## Historical comparison with frozen plans

The following are previously inspected 123-session results, evaluated after the freeze using only the selected method/gate/cut and the same cooldown. They are research comparisons, not independent prospective results. Calibration alternatives are scored for descriptive reliability only; no alternative or new cut was selected from these outcomes.

| Target | Brier raw → selected | Log loss raw → selected | ECE raw → selected | Minute precision | Event precision (95% CI) | Event recall | Events hit/total | False/session |
|---|---|---|---|---:|---|---:|---|---:|
| Base 3m | .2000→.1564 | .5905→.4835 | .2075→.0184 | 84.47% | 43.63% (41.76–45.50) | 90.63% | 445/491 | 4.67 |
| ATR expansion 5m | .2383→.2383 | .6692→.6692 | .0161→.0161 | 48.37% | 31.84% (30.88–32.81) | 80.91% | 1,339/1,655 | 23.31 |
| Fall 5m | .0651→.0168 | .2663→.0812 | .1939→.0023 | 8.33% | 8.72% (4.86–12.77) | 5.93% | 15/253 | 1.28 |
| Failed recovery 5m | .1905→.0754 | .5418→.2521 | .2965→.0105 | 28.54% | 23.14% (20.86–25.32) | 65.88% | 224/340 | 6.05 |
| Bull trap 3m | .0833→.0833 | .2989→.2989 | .1986→.1986 | 8.98% | 8.98% (5.47–12.61) | 79.31% | 23/29 | 1.89 |

`historical-comparison.csv` also reports full minute recall, coverage, abstentions and precision/recall confidence intervals. Coverage is 74.24%, 73.12%, 2.05%, 18.53% and 28.26%, respectively; abstentions 3,972, 9,453, 34,451, 12,479 and 650. `historical-regimes.csv` includes 85 conditional trend/volatility/structure population diagnostics, recomputing the fixed threshold/cooldown within each stratum. None replicates a qualified selection tier.

### Strict advance-warning evidence

Fall's true distinct-event emissions are joined to the existing directional onset label; a strictly earlier candle-close time is counted as advance detection. Of six detected selection events, two strictly precede onset and four occur at/after onset. Strict event recall is 2/54 = 3.70% (session-block 95% interval 0–8.77%), median strict lead 1.5 minutes (range 1–2). Historical comparison yields seven early and eight at/after onset, strict event recall 7/253 = 2.77% (1.08–4.80%), median strict lead three minutes (range 1–3), despite the four-minute median future barrier-touch lead. Actual publication delay may reduce this theoretical lead further. Base/failure onset is not an independently recorded future phenomenon in the conditional target definitions; base has 16 already-confirmed states among 82 detected selection events and 126 among 445 historical hits. Failed recovery historical hits include seven already-confirmed recovery states. Trap labels are terminal outcomes after an observed breach, so a strict pre-breach warning is unavailable. Expansion gives a three-minute median future range-touch lead, with no directional onset interpretation. No advance-warning value is fabricated for the conditional targets.

### Matched baseline comparison

Baseline comparison recomputes CAL01 cooldown metrics rather than directly mixing older Phase 5A/5C event grouping values. The full-population comparison uses saved Phase 5A and Phase 5B probabilities at .50 and new frozen raw scores at .50. V2 CAL01 comparison uses only its third OOF window (Nov 25–Dec 24), exact decision time and matching binary labels; same R02 event groups used for the comparison. Raw V2 and calibrated V2 plan probabilities are reused from WF01R and CAL01. No legacy classifier is reloaded for fitting. All prior evaluation dates are inspected research data. Matched ranking AP and selected event precision demonstrate mixed results.

| Target | Matched rows | V2 selected AP | V3 selected AP | V2 selected event precision | V3 selected event precision |
|---|---:|---:|---:|---:|---:|
| Base 3m | 2,934 | .8715 | .8721 | 44.26% | 42.05% |
| ATR expansion 5m | 6,386 | .5354 | .5460 | 32.37% | 32.12% |
| Fall 5m | 6,386 | .0796 | .0539 | Undefined (no alerts) | 14.58% |
| Failed recovery 5m | 2,916 | .2633 | .2741 | 24.55% | 22.28% |
| Bull trap 3m | 174 | .0843 | .4059 | Undefined (no alerts) | 4.92% |

`matched-baselines.csv` contains 45 full and matched rows with raw/selected, V2, Phase 5A and Phase 5B results. The Phase 5A raw matched AP values .8741/.5465/.0539/.2741/.4059 show that the compact feature subset and sigmoid calibration maintain similar rankings, with no independently established event-precision superiority. A higher AP on 174 rare trap samples is particularly weak evidence. Calibration primarily adjusts probability scale, leaving monotonic ranking unchanged apart from ties for isotonic.

## Research-only inference contract

Release `SEL-R02-01` manifest SHA-256 `cfb4d4a60e9d4ffb346a3c62f4c1fc906003fc10eff40538b1d367e18b43d59a`. Frozen plan SHA-256 `f1852ae045ae00efc169a15f92cf472ce023ddeeb71ea5f4d261851c45b160e6`; both digests verified by the offline loader. Model hashes, exact ordered features/order digest, full feature schema hash, target/horizon, chosen calibration parameters and calibration hash, threshold and dedup/policy hash are stored in `plans.json`, per-target calibrator/threshold JSON and release manifest. The 47 manifest entries include fitting, method-selection, threshold and historical comparison Parquets and detailed CSVs. Hashes of all five original classifier files remain pinned to OPT. Activation and qualification are false; no routes, configuration flags or serving model mapping were changed.

`src/bel_v2/calibration/selective_r02.py` reuses CAL01 methods, gates, `Population`, qualification policy and chooser. `selective_r02_inference.py` is an offline-only adapter reusing the existing trusted model scorer and decision-gate logic. `src/bel_v2/experiments/engine.py` adds an optional trusted dataset-pin parameter; default R01 behavior is unchanged. The adapter requires the independently pinned release digest, exact ordered features, model/calibrator/threshold hashes, UTC valid continuous-session minute, fresh decision/availability/feature clocks, valid quality and authorized cohort. Unknown categories, required missing values, future observations, stale clocks and wrong schema fail closed. Genuine live receive-time availability must be supplied by the trusted upstream archival source; distinct publication time is optional if unavailable. Historical input reports the SQL close proxy. Every accepted estimate returns `RESEARCH_ONLY`, `qualified=false`, `NO_TRADE` and probabilities separately. No live or serving endpoint was activated. The existing .NET `BelSignalDecisionService` remains pinned to CAL01 and rejects unrecognized releases. Its existing no-promotion, gate, stale-data and archive tests passed. Phase 6 may wire the offline research plans into approved prospective archival with a separate change; this phase has not done that.

## Phase 6 prospective protocol (prepared, not started)

1. Pin `SEL-R02-01` manifest, `plans.json` and original shortlist before the first prospective session. Use all five fixed diagnostic plans above and their exact feature ordering, category/missing-value behavior and same CAL01 cooldown. No calibrator refit, feature changes, threshold changes or alternative model selection after observation begins. Keep every plan `NO_TRADE` and `RESEARCH_ONLY` regardless of research call.
2. Require separate authorization and verified NSE calendar/session, data quality and real availability clocks. Observe at least **30 genuinely unseen trading sessions** after this freeze. Include missing/failed sessions in coverage reporting; if a session is incomplete, retain it with an explicit quality exclusion and do not manufacture bars or labels. Continue beyond 30 sessions where insufficient distinct events exist, especially bull traps. Do not selectively discard adverse weeks.
3. Record a durable unique identifier per symbol, target, model/calibrator/threshold hash and observation time, with model version, raw and calibrated probabilities, diagnostic call, gate, abstention, clock/quality details, feature values and ordered schema, UTC observation/availability/calculation/decision times and session date (IST), reception/processing timestamps and actual provider publication time when available. Keep real observed clocks separate from historical proxy. Record failed and unavailable predictions as well as successful ones; deduplicate and preserve append-only evidence across restarts.
4. After horizons mature, an independent chronological outcome evaluator uses the frozen R02 target definitions, actual completed valid future bars, preserved session boundaries and original signal availability. Determine strict directional onset and independent outcomes in hindsight, without letting that information update stored predictions or features. Reuse positive event grouping and same horizon cooldown. Report minute/event counts, precision, recall, coverage, false alerts/session, strict advance lead, calibration reliability, missingness, drift and regime results including session-resampled intervals. Conditional base/failure/trap outcomes must remain identified as conditional; use genuine onset timing only where the label supports it.
5. Predeclare CAL01 qualification unchanged: >=30 prospective sessions, >=10 signal sessions, >=50 minute calls, >=30 distinct events, >=20 detected events, minute and event recall >=20%, coverage >=1%, <=1 false alert/session, and both precision lower 95% bounds >=70%/80%/90% for the claimed level. All gates must hold on the genuinely prospective sample. Do not qualify from overlapping repeated calls or a high point estimate alone. More sessions are required if counts or uncertainty are inadequate. At the terminal review report the frozen prospective evidence and continue NO_TRADE if unsupported. Reserve separate subsequent sessions for any later model/threshold research; never retune using this prospective evaluation sample.

## Verification and change inventory

- New source `src/bel_v2/calibration/selective_r02.py`, `selective_r02_inference.py`, `tests/test_bel_v3_selective_r02.py`, isolated `SEL-R02-01` release. Modified `src/bel_v2/experiments/engine.py` for the optional pinned research dataset. New docs, training log, test logs and integrity snapshots. The first run stopped before any calibrator fit due to metadata indexing; corrected index retention and reran. All five plans completed with zero classifier refits. Tests train only small synthetic estimator/calibration fixtures where appropriate, with no changes to protected models.
- Python targeted regression **40 passed, 1 skipped** (the optional isolated .NET archive fixture was absent). Fifteen actual frozen inference rows across the five targets verified against saved historical probabilities, repeat determinism, model/schema/order/clock checks, unknown hash rejection, invalid values, stale/future timestamps, missing cohort and NO_TRADE. .NET Release regression **9 passed** for existing decision guards and isolated archive behavior. Debug binary initially contained no matching tests; Release test execution confirmed the intended tests ran. No new serving code in .NET or Angular.
- Before/after read-only SQL counts identical, 498,296 candles, 6 collection statuses, 1 live status, 12 predictions, 0 paper signals, 6 migrations. Entire ordered candle digest `6c18932c7d66aaf1f1efc9ef00b1db21b10992d376c7185626ad0bba15609d59`. Protected data tree 955 files digest `d35a2a55ac2c0dceb2ae1c3eb986ef8730053d8c43c9594395092c2a81bcdc9e`, models 11,506 files digest `e05cdca4b8b89fee0aac4177b7c804e860cc2682a44d0e2820df31628c4f9817`, both unchanged. R02, OPT-R02-01, CMP-R02-01, LGB-R02-01 and CAL01 manifests and archived file hashes verified. R01 and WF01R protected by entire tree digests. No provider requests, migrations, broker orders, data overwrites or serving activation.

**Phase 6 readiness:** the five research plans and prospective evaluation protocol are frozen. Outcomes remain unqualified. Calibrated probabilities are more reliable for three classifiers on existing data, but none meets event-count/recall/false-alert/precision requirements. Genuine prospective observation, actual availability and event sample sizes remain required. Phase 6 has not started.
