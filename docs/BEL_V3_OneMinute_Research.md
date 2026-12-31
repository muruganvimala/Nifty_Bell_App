# BEL V3 isolated next-minute research extension

2026-12-31 | OFFLINE_VERIFIED | RESEARCH_ONLY | NO_TRADE

## Audit and experiment scope

R02 already contains 14 next-minute movement labels, including close, excursion and first-touch percentage/ATR labels. Prior BEL-EARLY-1M-V1 experiments predict 3?5-minute outcomes. The five SEL-R02-01 plans use 3/5-minute horizons. This release reuses six existing next-minute excursion/range labels and adds two direction and two recovery definitions. No original dataset, feature schema or frozen plan was edited.

Dataset R02 contains 237,950 rows, 739 eligible sessions and 107 fields. Use the existing common C-eligible population and its ordered 72 candidate fields, removing training-constant fields separately in each fit. All 29 unavailable advanced features remain excluded. Missing optional technical/context inputs use the existing training-only transformer, with missingness indicators.

## Definitions and chronological boundaries

Direction uses next completed close versus current close with a 0.05% band or 0.5 prior ATR band. DOWN=0, SIDEWAYS=1, UP=2. Fall/rise excursions and range expansion reuse R02 0.3% and 2 prior ATR barriers. Recovery is conditional on observed drawdown >=0.3%, followed by next-close gain >=0.3% or 2 prior ATR. Recovery is a new conditional definition and is not substituted into frozen recovery models. Last anchors, gaps and session crossings are excluded. Only anchor features enter models.

Three existing expanding development folds, whole-session embargo, fixed seed 29, 32 rounds, depth 3/eight leaves, plain versus balanced weights. Choose weighting from development OOF average precision. Final fits end December 30, 2025. No classifier trains on 2026 data. 70 reload-verified model artifacts comprise 60 fold fits and ten final classifiers. Ordered names, hashes and fitted preprocessing are stored per bundle and plan.

Calibration uses the first 20 reserved calibration sessions for fitting, skips one session, selects raw/sigmoid/isotonic/temperature by Brier on the next 19 sessions, skips another session, and audits on the remaining block. This is exploratory method selection with limited samples, without a statistical reliability guarantee. The fixed 0.50 diagnostic cutoff is not tuned or qualified. Previously inspected July?December sessions are historical comparison research.

## Actual historical comparison

| Target | Class | Rows | PR-AUC | Precision | Recall | Brier | Event precision | Event recall | False alerts/session |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| VOLATILITY_EXPANSION_range_pct_1 | 1 | 35644 | 0.0280 | Unavailable | 0.0000 | 0.0048 | Unavailable | 0.0000 | 0.0000 |
| FALL_excursion_pct_1 | 1 | 35644 | 0.0301 | Unavailable | 0.0000 | 0.0008 | Unavailable | 0.0000 | 0.0000 |
| RISE_excursion_pct_1 | 1 | 35644 | 0.0121 | Unavailable | 0.0000 | 0.0025 | Unavailable | 0.0000 | 0.0000 |
| VOLATILITY_EXPANSION_range_atr_1 | 1 | 35644 | 0.1275 | 0.3525 | 0.0254 | 0.0501 | 0.3077 | 0.0249 | 0.7317 |
| FALL_excursion_atr_1 | 1 | 35644 | 0.0353 | Unavailable | 0.0000 | 0.0126 | Unavailable | 0.0000 | 0.0000 |
| RISE_excursion_atr_1 | 1 | 35644 | 0.0424 | Unavailable | 0.0000 | 0.0209 | Unavailable | 0.0000 | 0.0000 |
| recovery_pct_1 | 1 | 5672 | 0.0338 | 0.0606 | 0.2222 | 0.0213 | 0.1111 | 0.2500 | 0.2000 |
| recovery_atr_1 | 1 | 5672 | 0.0277 | Unavailable | 0.0000 | 0.0077 | Unavailable | 0.0000 | 0.0000 |
| direction_pct_1 | 1 | 35644 | 0.8504 | 0.7618 | 0.9999 | 0.1708 | 0.5106 | 0.9997 | 46.7642 |
| direction_pct_1 | macro | 35644 | 0.4134 | 0.4762 | 0.3335 | 0.3746 | Unavailable | Unavailable | Unavailable |
| direction_atr_1 | 1 | 35644 | 0.7144 | 0.6686 | 0.9999 | 0.2186 | 0.5053 | 0.9999 | 60.1789 |
| direction_atr_1 | macro | 35644 | 0.3868 | 0.4229 | 0.3335 | 0.4909 | Unavailable | Unavailable | Unavailable |

Direction class 1 is SIDEWAYS. Its high class precision accompanies near-majority predictions and macro recall near one third. It does not demonstrate useful UP/DOWN discrimination. Percentage event warnings mostly abstain at 0.50. ATR range expansion has limited precision and recall. No candidate qualifies.

Complete raw/calibrated development, calibration-audit and comparison metrics, session-bootstrap event confidence intervals, positive counts, coverage and target-touch lead are in `models/bel_v3_experiments/MINUTE-R02-01/metrics.csv`. One-minute target-touch lead is bounded by one minute and is not evidence of warning before price movement starts. Latency in plans measures restored batch classifier inference per row; it excludes feature construction and network time.

## Integration and prospective readiness

Added isolated Python POST `/v3/minute-research/predict` and .NET GET `/api/bel/v3/minute-research?asOfUtc=...`. The .NET route obtains the existing completed feature prefix. Python verifies schema, model bundle hashes, feature order, source/availability clocks and R02 profile. Returns actual raw/calibrated probabilities, model version/hash, horizon, quality, timestamps, latency and explicit unavailable reasons. Recovery without a preceding decline stays unavailable.

Angular explicitly selects 1/3/5-minute prediction horizons independently of chart interval. One minute invokes this experimental release. Three/five minutes retain frozen SEL plans. Historical/replay frame staging is preserved. New live observations are disabled pending independent approval. The scheduled five-plan observer, thresholds and scheduler are untouched.

The currently running services were not restarted. The new backend routes require a subsequent authorized application restart. Existing running services may report experimental API unavailable until then. New routes were tested in an isolated FastAPI HTTP client with actual artifacts; the .NET route compiled in isolated output. Full running-stack browser inference for the new release remains pending.

Prospective protocol and pinned model hashes are in `BEL_V3_OneMinute_ProspectiveProtocol.json`. Require at least 30 unseen sessions and existing qualification support/precision criteria, original availability clocks, independent matured one-minute outcomes, event deduplication and no retuning. Advanced OBI/OFI/liquidity/derivatives require a separate observed dataset and separate experiment version.

## Verification

{"existingModelsUnchanged": true, "datasetsUnchanged": true, "frozenFivePlansVerified": true, "sqlCounts": {"MarketCandles": 499329, "MarketCollectionStatuses": 6, "MarketLiveCollectorStatuses": 1, "PredictionHistory": 37, "BelPaperSignals": 0, "__EFMigrationsHistory": 6}, "priorSqlUnchanged": true}

Python targeted tests: 15 passed, 1 skipped (existing isolated archive fixture), existing TestClient deprecation warning. Angular 46 passed, production build passed. Isolated .NET Release build 0 warnings/errors, existing V3 regression tests 5 passed. Existing scheduler is read back separately. No provider access, database writes, orders or live activation during this extension.

## Subsequent end-to-end verification

The December 31 offline integration run completed. Actual .NET/Python session replay, browser horizon selection, SignalR replay transport and independent outcomes passed. See [integration evidence](BEL_V3_OneMinute_Integration.md). Offline services were stopped and the existing 08:55 task remains unchanged. Experimental live activation remains disabled.
