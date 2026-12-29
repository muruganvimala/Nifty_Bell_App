# BEL V3 Phase 5C — Feature optimization and model selection

**2026-12-29 | OFFLINE_VERIFIED | RESEARCH_ONLY | NO_TRADE**

## Scope and selection protocol

Isolated research release `D:\Personal\Project_tut\NiftyLightGBM_App\models\bel_v3_experiments\OPT-R02-01`. Six targets and nine algorithm/target combinations were chosen from Phase 5A/5B evidence: LightGBM base 3m, ATR expansion 5m, fall excursion 5m, failed recovery 5m, bull trap 3m and direction 15m; XGBoost base 3m and Logistic Regression fall 5m and direction 15m. Direction is evaluated as a weak research comparison and was excluded from the five-target freeze before training. All combinations use the Phase 5A nominee's original A/B/C eligible profile and identical R02 population and labels, with fold timestamp, session, event group, horizon and outcome equality checked. Unavailable order-book, flow, liquidity and derivatives fields remain excluded.

The original three development folds, session-level embargoes and purged trap samples are reused. Each frozen parent retains its exact hyperparameters and weighting; no second algorithm or hyperparameter grid was trained. The full profile excludes target-cohort constants and uses available schema columns in original order. The reduced control is the saved Phase 5A/5B model, re-scored and checked against the saved fold probabilities. Top 20 and top 30 select among the parent's ordered retained features using native training-sample contributions from two chronological blocks of the current fold's training history. The stable subset uses top-20 frequency across these training blocks and earlier available folds only, with a fixed 25-feature cap and minimum 10. Earlier fold selections cannot use later fold evidence. All subset fits reuse the existing training-only encoder and model parameters, and preserve schema ordering. Identical subsets share a fit.

Group ablation is bounded to the two C-profile LightGBM priorities (base and ATR expansion), testing each of market, technical, volume, regime, movement, recovery and trap groups against the existing reduced control. Volume includes raw and relative volume, same-clock volume and VWAP-derived fields. Technical includes returns, momentum, volatility, support/resistance and the completed-5m block return. Removing direct groups may leave correlated indirect information in other groups; these experiments measure incremental contribution under the existing feature framework.

Selection was predeclared in `optimization.py` and `config.json`. A compact variant must reduce features by at least 20% on average across development folds, be within 0.005 AP of the control, have a paired mean session AP difference lower 95% bound of at least -0.005, satisfy at least two of three fold AP tolerance checks and pass event guards. Event recall/precision may fall by at most two percentage points, and false alerts/session may increase by at most 0.25. Direction uses balanced accuracy and macro F1 tolerance of one percentage point. Larger/noncompact candidates and algorithm replacements require at least +0.002 pooled AP, a strictly positive paired interval lower bound and the same event guards. Choose the most compact qualifying development proposal, or keep the reduced control. The final development-only fitted proposal faces the same guard on January–March 2026 tuning; failure reverts to the frozen reduced control. Alternatives must demonstrate improvement against the selected LightGBM on both development and tuning. No calibration or July–December comparison outcomes are used; the 2026 Parquet read selects only the tuning partition. Fixed 0.50/argmax scores are diagnostic evaluation conventions. No threshold or calibration fitting was performed.

Session uncertainty uses 1,000 paired bootstrap replicates of per-session AP differences (sessions containing both binary classes or all direction classes), and 400 session-bootstrap replicates for event precision/recall. These unadjusted exploratory intervals and repeated research-date use cannot establish independent statistical qualification. The compactness guard is a predeclared research tolerance, not a confirmatory noninferiority trial.

## Feature importance and stability

Native LightGBM/XGBoost TreeSHAP contributions were obtained with `pred_contrib`/`pred_contribs`; encoded columns belonging to the same original feature are aggregated. Logistic Regression uses standardized numeric/one-hot coefficients and absolute linear contributions; its signed encoded coefficients are saved by fold and class. Attribution uses up to 1,024 deterministic rows per chronological training block and validation fold. Validation permutation uses 16 evenly spaced complete available validation-session groups, two deterministic circular within-session shifts per feature, keeping its encoded columns together. Validation permutation and SHAP diagnostics are descriptive and do not select features. Redundancy reports record absolute train-only Pearson correlations >=0.90; the original reduced profile uses the R02 0.95 removal rule. Importance is normalized within fold for cross-fold summaries; missing features are identified by their actual fold count. A high attribution in one available fold is weak stability evidence.

| LightGBM target | Dominant or repeatedly important features | Mean validation-rank Spearman | Mean top-10 Jaccard |
|---|---|---:|---:|
| Base 3m | rebound, RSI, relative volume, volume | .778 | .433 |
| ATR expansion 5m | expansion, RSI, relative volume, realized volatility | .859 | .587 |
| Fall 5m | realized volatility, ATR, open; NATR available in fewer folds | .747 | .433 |
| Failed recovery 5m | rebound, RSI, drawdown, 30-minute return | .784 | .433 |
| Bull trap 3m | resistance distance, acceleration, realized volatility | .281 | .253 |
| Direction 15m | open, ATR, realized volatility; NATR available in fewer folds | .884 | .581 |

Rebound accounts for mean normalized importance 54.78% in base formation and 59.38% in failed recovery, with mean permutation AP losses .0715 and .1354, each positive in all three folds. ATR expansion's expansion and RSI features show mean permutation losses .0234 and .0203, positive in all three folds. Fall's realized volatility attribution is high but its mean permutation AP drop is negative (-.0052); attribution magnitude alone is insufficient evidence for standalone contribution. Bull trap rank stability is weak and rare event counts constrain attribution. XGB base rank Spearman .768; LR fall .746; LR direction .725. LR direction's important linear contributions include NATR, open, ATR, minusDI and plusDI. NATR is not retained in all folds, so the contribution means cannot be interpreted as constant reliance. Correlation/SHAP/permutation analyses are model-dependent and do not imply causal market mechanisms.

### Group-wise ablation

Pooled development AP change versus the matching reduced control. The paired session AP interval for removal of recovery in base is [-.0101,-.0051], while removal of technical in expansion is [-.0239,-.0171]. These are the strongest direct-group effects within this limited experiment. Volume removal also deteriorates paired session AP in both, supporting retention of genuine volume-derived context. Other group changes are small and dependent on overlapping inputs.

| Removed group | Base 3m AP change | ATR expansion 5m AP change |
|---|---:|---:|
| Market context | +.0005 | -.0008 |
| Technical | -.0017 | -.0221 |
| Volume | -.0009 | -.0026 |
| Regime | -.0003 | +.0002 |
| Movement | +.0006 | +.0003 |
| Recovery | -.0062 | -.0001 |
| Trap | +.0003 | approximately 0 |

Detailed fold-specific features, grouping and correlations are stored in every algorithm-target's `feature-plans.json`, `importance.csv`, `coefficients.csv`, `correlations.csv` and `paired.csv`. Aggregate [feature importance](BEL_V3_Phase05C_FeatureImportance.csv) contains 410 rows, [importance stability](BEL_V3_Phase05C_ImportanceStability.csv) 27 pairwise comparisons. Direct volume removal does not erase all downstream volume-dependent signals. Unavailable advanced groups were never reconstructed or fitted.

## Subset comparison and final research selection

Pooled development AP for LightGBM, on identical eligible rows. Top choices and stability decisions come only from training and development evidence; tuning is a frozen second check. Three of five frozen targets meet the compactness rule. Fall top20 passes development but fails tuning (paired lower bound -.0075), so the reduced control remains. Bull trap has unstable importances and none of its variants qualifies. Direction top20 passes the compactness check but remains outside the predeclared five-target freeze.

| Target | Reduced | Full | Top 20 | Top 30 | Stable | Selected final |
|---|---:|---:|---:|---:|---:|---|
| Base 3m | .8902 | .8919 | .8908 | .8904 | .8893 | Top 20 |
| ATR expansion 5m | .5773 | .5771 | .5760 | .5767 | .5758 | Top 20 |
| Fall 5m | .2274 | .2305 | .2288 | .2280 | .2295 | Reduced |
| Failed recovery 5m | .2926 | .2903 | .2895 | .2923 | .2905 | Top 30 |
| Bull trap 3m | .2023 | .2173 | .2051 | .2066 | .2086 | Reduced |
| Direction 15m (macro) | .3830 | .3843 | .3833 | .3830 | .3826 | Top 20, excluded from freeze |

Base top20 paired lower bounds -.0008 development and -.0020 tuning. Expansion top20 -.0018 and -.0022. Failed recovery top30 -.0013 and 0.0, with equal AP to displayed precision in tuning. XGB base top20, LR fall reduced and LR direction top20 show no robust improvement on both stages under the predeclared rule. XGB base has worse event precision and more false warnings; LR fall loses recall; LR direction improves tuning AP but its development paired interval includes zero. All final candidates retain LightGBM. No operating threshold is selected.

### Selected frozen candidates: tuning metrics

These January–March 2026 research scores are not results on independent prospective sessions. The selected binary metrics include event and minute performance at the unchanged evaluation cutoff. Overall AP and per-regime performance are measured on identical eligible populations relative to the reduced model.

| Target | AP | Balanced accuracy | Minute precision / recall | Coverage | Detected / total events | Event precision (95% CI) | Event recall (95% CI) | False/session |
|---|---:|---:|---|---:|---:|---|---|---:|
| Base 3m | .8883 | .7091 | 86.59% / 82.94% | 72.98% | 247/275 | 40.10% (37.94–42.15) | 89.82% (86.81–92.68) | 6.15 |
| ATR expansion 5m | .5853 | .5554 | 62.72% / 25.02% | 19.31% | 497/785 | 39.07% (37.12–40.96) | 63.31% (59.97–66.50) | 12.92 |
| Fall 5m | .2768 | .6684 | 17.55% / 56.35% | 25.33% | 200/389 | 36.50% (32.31–40.38) | 51.41% (42.46–59.53) | 5.80 |
| Failed recovery 5m | .3019 | .7528 | 23.48% / 80.44% | 35.05% | 186/201 | 31.74% (29.37–33.72) | 92.54% (89.12–95.41) | 6.67 |
| Bull trap 3m | .2887 | .6855 | 21.80% / 59.18% | 25.58% | 29/49 | 21.80% (14.28–29.42) | 59.18% (42.84–78.95) | 1.73 |

The 62-row [advance-warning diagnostic](BEL_V3_Phase05C_AdvanceWarnings.csv) distinguishes onset from future-target touch. Fall tuning detects 99 events before directional onset and 101 at/after onset, with median zero minutes to onset. Its median future-target touch lead is four minutes. Base detects 80 already-confirmed bases among 247 positive episodes. Failed recovery includes 16 already-confirmed recovery states. Trap is evaluated after observed breach; volatility expansion has a median four-minute future range touch with no directional onset interpretation. Therefore high minute precision for base cannot establish advance recovery or swing trading accuracy.

[Regime diagnostics](BEL_V3_Phase05C_Regimes.csv) contain 917 class/variant/scope rows for trend, volatility and structure, separately from per-session and time-of-day `slices.csv`. For example, base top20 tuning AP varies from .8226 in weak downtrend (1,485 rows) to .9231 in weak uptrend (1,244 rows); strong downtrend AP .8463 and sideways .8945. Regime-specific event denominators are calculated within each subset, so aggregate event precision cannot be inferred by averaging these strata. Each target's `metrics.csv` includes ROC-AUC, balanced accuracy, AP and event bounds for all development variants and available tuning proposals.

## Frozen shortlist for Phase 5D

Five isolated, hash-verified LightGBM files under `OPT-R02-01/shortlist/`. Exact ordered feature names, ordered schema hash, parameters, training ranges, seed, weight modes, model SHA-256 and source metadata are pinned in `shortlist.json`. The copied reduced models have identical hashes to their existing serving-independent research artifacts. No production mapping or model activation is changed.

| Target | Parent reduced fields | Frozen fields | Trees | Weighting | Artifact SHA-256 |
|---|---:|---:|---:|---|---|
| Base 3m | 56 | 20 | 30 | Class | `6ab9028f18199c4e3603f6dfe852e2af074319a180b342b09413c7d94e261ff3` |
| ATR expansion 5m | 56 | 20 | 40 | Plain | `70473c333517e468bbf55873a408c8e1649b2b7ae115b49b0638647f44761bcb` |
| Fall 5m | 39 | 39 | 37 | Class | `e2edf9eada93f981c8d761c542620d005f6a6ec8875d04a3a0e30210149313bd` |
| Failed recovery 5m | 56 | 30 | 38 | Class | `d3955898a5d572f68af4ae830a3fbd4e1e46139e75477833544ff715863e21d8` |
| Bull trap 3m | 34 | 34 | 40 | Class | `4cc01d6a3d4627fcb1c568d33ef0aa832d785a69a99c5c4f1b518328e7b037f1` |

The five candidates use 143 instead of 241 parent features in total (40.7% reduction across the independent inputs). Base and expansion reduce from 56 to 20 each. Failed recovery reduces from 56 to 30. This is a complexity reduction under the specified exploratory guards; it does not establish improved independent predictive reliability.

## Verification, artifacts and limitations

- Six completed targets, nine algorithm/target combinations, 157 newly fitted models and five frozen candidate files. All new model files were reloaded and their sampled deterministic inference independently checked against saved predictions; maximum float32 difference `5.960464477539063e-08`. All 288 release manifest entries verified. An initial run was stopped to harden JSON serialization of NumPy scalars. The resumed run verified existing partial fits against exact training/feature/parent identity and reused them; no protected release was overwritten. Successful resumed run wall time 206.27 seconds, excluding the initial interrupted work. Training and diagnostic scripts used three workers, fixed seeds and bounded model configurations.
- Targeted Python regression run: **26 passed** (`test_bel_v3_optimization.py`, `test_bel_v3_comparison.py`, `test_bel_v3_focused.py`, `test_bel_v2_experiments.py`). No .NET/Angular source changes. New files `src/bel_v2/experiments/optimization.py`, `optimization_diagnostics.py`, `tests/test_bel_v3_optimization.py` and isolated output release. Each target/algorithm directory retains fold predictions, tuning-only predictions, all metrics, feature selection evidence, hashes, model files and attribution/ablation details. The diagnostics and test/training logs are saved in the .NET docs folder.
- Both baseline manifests and R02 manifest and source files checked before and after. SQL row counts unchanged (MarketCandles 498,296; collection statuses 6; live statuses 1; PredictionHistory 12; BelPaperSignals 0; migration rows 6). Full ordered candle content digest before/after identical: `6c18932c7d66aaf1f1efc9ef00b1db21b10992d376c7185626ad0bba15609d59`. Prior protected data (955 files) digest `d35a2a55ac2c0dceb2ae1c3eb986ef8730053d8c43c9594395092c2a81bcdc9e`. Prior protected models (11,216 files including original serving, R01-related artifacts, WF01R, CAL01, LGB-R02-01 and CMP-R02-01) digest `8f90e8c9ddf33eb85b173cfcbc4dc00612aa80823e91fa7ea91c6ef36552c84d`, identical before/after. R02 manifest `1a5f59d1fa15b12aa5c9e05861066d123c36300925fa5a089c4ebbd9fce52f98`; new release manifest `1e92275459b032a4690519bdfbd807612b1e70ca90b671a70213091841ceacfd`.

Phase 5D can use only these frozen shortlist files and their exact training/feature metadata under a separately defined evaluation plan. Calibration and historical comparison outcomes remain unconsumed by Phase 5C. Research comparisons use previously inspected historical data and repeated hypothesis testing; genuine unseen sessions, publication timing and unavailable advanced features remain important limitations. None of the candidates is qualified to trade or ready for deployment. No calibration, threshold changes, provider requests, migrations, broker orders, live collection or production activation occurred. **RESEARCH_ONLY / NO_TRADE preserved. Phase 5D has not started.**
