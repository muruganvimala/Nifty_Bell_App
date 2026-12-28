# BEL V2 Phase 11 · BEL-FEATURES-1

2026-12-28 · OFFLINE_VERIFIED · research only. [Coverage](BEL_V2_Phase11_Coverage.md) · [Quality](BEL_V2_Phase11_Quality.md) · [Leakage](BEL_V2_Phase11_Leakage.md) · [Gap recovery](BEL_V2_Phase11_GapRecovery.md) · [Readiness](BEL_V2_Phase11_Readiness.md)

Python project relative paths below. The ordered dictionary is data/bel_v2/R01/schema.json. Each field has a name, unit, source, physical type, first profile and version. Read metadata.parquet by decisionUtc and look up clocks by source, then missing by individual name. Group clocks apply to derived outputs, not each underlying tick. Numeric values are doubles, categories are strings. Only use the named feature columns, never the index as a predictor.

|Profile|New sources|Total|Reduced in each of three folds|
|---|---|---:|---:|
|A|Minute 42, Completed5 6|48|35|
|B|Index5 7|55|41|
|C|Regime 5, Movement 4, Recovery 4, Traps 4|72|58|
|D|Book 6, Flow 3, Liquidity 7|88|58|
|E|Futures 6, Options 6|100|58|
|F|Diagnostics 7|107|64|

## Formula ownership

- BelPressure snapshots supply session cumulative typical-price VWAP, EMA9/20, exponentially smoothed RSI and true range (14), preceding 20-volume mean and preceding ten-bar levels. Price distances and returns are fractions, VWAP slope is a price difference. A signed body and absolute wicks differ from Phase 10's wick/body evidence. Close position is undefined on a flat bar.
- BelMarketRegimeCalculator supplies EMA50, directional indicators, trend, structure, volatility and context. Relative strength subtracts each synchronized index close/open return from BEL's completed five-minute block return. This differs from rolling r5. Time is elapsed minutes from the open and .NET weekday number.
- BelMovementService adds prior ATR, previous complete session levels when available, same-clock volume against at least two complete reference sessions, prior-window standardized returns and CUSUM diagnostics. Fall/rise stages and scores come from Phase 8. Phase 9 supplies current recovery and base states. Phase 10 supplies current directional states separately for percent and ATR. Scores are rules, never probabilities.
- Phase 3–6 snapshots supply signed depth imbalance, spread, microprice deviation, transition OFI and dynamics, lost levels, replenished quantities and absorption states. Current futures and earliest eligible option chain supply basis, return in percent, fresh OI, PCR, provider IV and skew. OI freshness is distinct from quote freshness. Missing inputs never become zero. Future crossing, eventual recovery, future swing levels and retrospective lead times are excluded.

## Interfaces

GET /api/bel/v2/features returns the latest row. Append /schema, /availability, /coverage, /quality or /status. Historical row, availability, coverage and quality accept ?asOfUtc=2026-12-24T08:30:00Z. Add &session=true on the base route for the ordered session prefix. Coverage counts measured values, not just schema membership.

BelFeaturePublisher follows the existing finalized movement worker and Phase 6A profile, after recovery and traps. It suppresses repeated timestamps and bounds memory to one session. BelV2:Features:Live and Archive default false. Prospective capture requires separately authorized Live mode, upstream dependencies and archive configuration. bel_v2_features uses the existing versioned Parquet.Net envelope and Python archive_reader. No new feed, order or decision path.

## Reproduction

Use a new directory and release ID. From the Python root, with the existing virtual environment, read-only SQL configuration and historical loopback host on 53847, use `python -m src.bel_v2.features.collect NEW_STAGE`. With frozen inputs and no host use `python -m src.bel_v2.features.build data/bel_v2/sources/R01 R02 D:/Project/nifty/nifty`. R02 is an example only. Verify manifest.sha256, then each file and input digest before use. Manifest includes code hashes, proxy range, order digests, labels and preprocessing. The version directory cannot be reused. Do not commit or publish market data.


## SHA-256 of compact JSON column orders

- A eebb959384874b26db5fca7f99e7584f464d97b9dfde7e5d053402d47753a2ef
- B e41b593e2cfe02bd5e9d7c45034a4dd98969c26e9165a18582872b49cf22fbd5
- C 53fef2a636f804626b5b286dc5c3d0357d82539ad748b437f6b14a9a716caa41
- D eefe966312d24b56fc9237afe4fa25ae5a4fe349a37a236a7e14fb057ed3aaa2
- E dc064fcd50012b0c701112569fd3f5c40ec1ecf3537438b12a19aed7286d1bd6
- F 7662adf0edc5be0202d68fd898eed3ef80ab8446e06c6e66b61f25825c651daf
