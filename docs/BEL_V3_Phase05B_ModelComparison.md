# BEL V3 Phase 5B — Controlled algorithm comparison

2026-12-29 | OFFLINE_VERIFIED | RESEARCH_ONLY | NO_TRADE

## Method and artifacts

The isolated Python release `models/bel_v3_experiments/CMP-R02-01` evaluates CatBoost, XGBoost and Logistic Regression against the saved Phase 5A LightGBM nominees. Ten targets cover every requested family, with fall at both 3 and 5 minutes. Each target uses the Phase 5A nominee's feature profile, the same ordered fold-specific retained features, target population, label definitions, three expanding development folds, session embargo and purged label windows. Each prediction frame was checked against Phase 5A for exact index, labels, event groups, session, partition and horizon. The original R02 107-feature schema, 29 unavailable inputs and stored data remain unchanged.

Each new algorithm compares two bounded configurations and plain/class-balanced weights using the first fold's inner chronological validation. CatBoost and XGBoost use 24 or 40 trees, depths 3 or 4, L2 values 4 or 12, learning rate .08. LR uses C=.03 or .3 with up to 300 iterations. The fixed seed is 29; each tree fit has two threads. Training-only preprocessing and categorical encoding reuse the Phase 5A utilities. After inner selection one configuration per algorithm is scored on the three outer folds and refitted on development data through December 30, 2025. The nominee is selected by mean development fold AP. All 2026 partitions are frozen evaluations, including tuning, calibration and previously inspected historical comparison. No calibration fitting or threshold selection occurred. LightGBM, prior and rule scores are reused exactly, which avoids repeated training. This is a controlled comparison of bounded models, with differing algorithm-specific search spaces.

## Results

AP is average precision, equivalent to the non-interpolated PR-AUC summary. Direction uses macro AP. Development columns use the mean of three fold AP values. Comparison columns use pooled July–December 2026 scores. Every selected candidate exceeds its contemporaneous prior and rule AP in this comparison. Full baseline and fold metrics remain available in the release.

| Target | Development nominee | Dev AP | LGB dev AP | Comparison AP | LGB comparison AP | ROC-AUC | Balanced accuracy |
|---|---|---:|---:|---:|---:|---:|---:|
| Direction 15m | LR | .3826 | .3787 | .3781 | .3747 | .5577 | .3673 |
| Fall 3m | LGB | .1723 | .1723 | .0317 | .0317 | .7609 | .5000 |
| Fall 5m | LR | .1991 | .1970 | .0533 | .0530 | .7428 | .5619 |
| Rise 5m | CAT | .2125 | .2107 | .0647 | .0642 | .6796 | .5000 |
| Base 3m | XGB | .8919 | .8909 | .8823 | .8817 | .7416 | .6106 |
| Recovery 15m | XGB | .1691 | .1683 | .0843 | .0886 | .6295 | .5000 |
| Failed recovery 5m | CAT | .2974 | .2946 | .2700 | .2751 | .8183 | .5000 |
| Bull trap 3m | LGB | .2290 | .2290 | .2230 | .2230 | .8452 | .7371 |
| Bear trap 5m | LGB | .2405 | .2405 | .2085 | .2085 | .7573 | .5000 |
| ATR expansion 5m | LGB | .5790 | .5790 | .5507 | .5507 | .6061 | .5674 |

LR direction beats LightGBM fold AP in all three development folds; LR fall, CAT rise and XGB base win two of three. XGB recovery and CAT failed recovery win only one fold, then lose pooled AP on the comparison period. Direction macro F1 is .2640, below LightGBM .2774. Four targets retain LightGBM. The six replacement nominees are small ranking improvements from development mean AP, with no convincing operational improvement.

### Fixed-cutoff diagnostic, historical comparison

Binary metrics use the existing 0.50 evaluation convention and direction uses argmax. A dash means undefined precision when no warning was emitted. The confidence intervals below refer to distinct events and use the existing 400-replicate session bootstrap. Full metrics retain class-specific direction, minute-level, session, trend/regime and time-of-day outputs for each algorithm and baseline.

| Target | Minute precision / recall | Coverage | Detected / true distinct events | Event precision (95% CI) | Event recall (95% CI) | False alarms/session |
|---|---|---:|---:|---|---|---:|
| Fall 3m LGB | — / 0% | 0% | 0/137 | — | 0% | 0 |
| Fall 5m LR | 8.47% / 15.30% | 3.12% | 51/253 | 20.08% (15.07–25.00) | 20.16% (14.29–25.35) | 1.65 |
| Rise 5m CAT | — / 0% | 0% | 0/356 | — | 0% | 0 |
| Base 3m XGB | 80.36% / 93.95% | 88.59% | 480/491 | 33.29% (32.29–34.17) | 97.76% (96.33–98.95) | 7.82 |
| Recovery 15m XGB | — / 0% | 0% | 0/136 | — | 0% | 0 |
| Failed recovery 5m CAT | — / 0% | 0% | 0/340 | — | 0% | 0 |
| Bull trap 3m LGB | 19.05% / 55.17% | 9.27% | 16/29 | 19.05% (10.11–27.28) | 55.17% (37.48–72.23) | .55 |
| Bear trap 5m LGB | — / 0% | 0% | 0/61 | — | 0% | 0 |
| ATR expansion 5m LGB | 57.07% / 33.91% | 26.42% | 1,097/1,655 | 37.34% (36.37–38.31) | 66.28% (63.49–68.79) | 14.97 |

LR fall 5m increases detected events from 49 to 51 relative to LightGBM but reduces event precision from 23.44% to 20.08% and increases false alarms from 1.30 to 1.65 per session. XGB base 3m increases recall from 87.17% to 97.76% while reducing event precision from 39.34% to 33.29%. These are unfavorable trade-offs for warning quality. The 144-row [onset diagnostic](BEL_V3_Phase05B_AdvanceWarnings.csv) covers the four algorithms at four evaluation scopes for every binary target. LR fall 5m detects only 21 events before onset and 30 at/after onset, with median zero minutes to onset despite a four-minute median future-target touch. XGB base detects 81 already confirmed bases among 480 events. Trap results remain conditional on an observed breach; ATR expansion measures a future range touch without directional onset.

### Paired statistical evidence

The paired analysis computes each algorithm's AP minus LightGBM AP on the same session, averages differences equally across sessions and uses 1,000 paired session bootstrap replicates for the 95% interval. Sessions missing a target class are excluded from this statistic only, not from pooled evaluation. Results in `paired.csv` are exploratory, without correction for multiple candidate comparisons. None of the 30 algorithm/target contrasts has a development paired AP interval entirely above zero. Some positive unadjusted historical comparison intervals occur for LR direction (+.0064, [.0010,.0121], 123 sessions), LR recovery 15m (+.0383, [.0055,.0755], 87 sessions), CAT ATR expansion (+.0024, [.0001,.0045], 123 sessions), XGB ATR expansion (+.0017, [.0004,.0031], 123 sessions). The latter three are not development nominees. LR direction's development interval is [-.0002,.0080]. Previously inspected sessions and multiple comparisons preclude independent statistical qualification. There is no robust evidence of a superior algorithm.

## Verification and resource use

- Ten targets, 120 new models (90 fold models and 30 final development fits). Every model was reloaded immediately and checked against original inference. Independent verification reloaded all 120 and compared deterministic repeated sampled inference with saved probabilities; maximum float32 deviation `2.9802322387695312e-08`. All 224 release manifest entries verified.
- Training wall time 225.13 seconds, three worker processes, up to two estimator threads each; sampled process-tree peak working set 2,617,229,312 bytes (2.44 GiB). Last sampled cumulative process CPU 726.45 seconds. Resource sampling began after training startup and is a sampled estimate, not a full-duration peak. Per-target elapsed times are in `candidates.json`; logs and sample CSV are retained.
- Python targeted regression: **16 passed**, zero failures (`test_bel_v3_comparison.py`, `test_bel_v3_focused.py`, `test_bel_v2_experiments.py`). No .NET/Angular source change.
- SQL before/after all six table counts match, including 498,296 candles. Ordered full candle SELECT digest `6c18932c7d66aaf1f1efc9ef00b1db21b10992d376c7185626ad0bba15609d59` matches under this phase's serialization method. This digest uses a separate serialization from Phase 5A. Protected data tree 955 files `d35a2a55ac2c0dceb2ae1c3eb986ef8730053d8c43c9594395092c2a81bcdc9e`; existing models tree 10,990 files `d9807708e4a8cab59a70f0a725630120aaeebf357a591db62fe35f230e43fed9`. Before/after identical. R02 and Phase 5A manifest files and all referenced artifacts independently hash-verified.
- R02 manifest `1a5f59d1fa15b12aa5c9e05861066d123c36300925fa5a089c4ebbd9fce52f98`; Phase 5A manifest `cb328eb0e6f12ed5c898fedd75b09a1ecc98250b717a6eb3a7ab2640ccd0724c`; new manifest `ee2c73a7ff5490b63155ede6989f636d8ce661f48d4204ee8bff036238676709`.

New Python source `src/bel_v2/experiments/comparison.py`, `comparison_diagnostics.py` and `tests/test_bel_v3_comparison.py`. The release includes `config.json`, `candidates.json`, `metrics.csv`, `paired.csv`, manifest and per-target `inner-search.json`, `models.json`, `metrics.csv`, `slices.csv`, `paired.csv`, three fold prediction Parquets, frozen 2026 predictions and twelve new serialized models. The model metadata contains target IDs tied to the R02 definitions, exact feature order and owner mapping, model hashes, parameters, weights, seed, classes, training ranges, sample counts and timestamps. Detailed evidence is retained in Phase05B training, resources, tests, advance warnings and before/after integrity files.

## Shortlist and Phase 5C readiness

Retain LightGBM base 3m and ATR expansion 5m as primary ranking candidates. Carry XGB base 3m as a research challenger, with LR direction and LR fall 5m as secondary comparisons. Keep LGB bull trap 3m and failed recovery 5m as research-only alternatives. Recovery and rise candidates emitting no warnings at the fixed cutoff are weak operational candidates. No challenger has demonstrated independently credible improvement. Existing NO_TRADE and RESEARCH_ONLY remain active. Phase 5C may reuse frozen fold scores after separate instruction. Calibration, threshold qualification, genuine unseen-session evidence and advanced observation coverage remain pending. No provider requests, orders, production activation, SQL writes or migrations occurred. Phase 5C has not started.
