# Live prediction readiness report

## Decision: not ready for live prediction

The original model and 75-feature schema remain intact and compatible, but
the current feed cannot satisfy the model's input contract: SmartAPI WebSocket
LTP ticks have null volume, which is rolled into null-volume candles, and the
Python adapter correctly rejects them. No live prediction or actual live
probabilities were produced in this audit.

## Actual data checks

### Local historical source inspected

The original Python repository's `data/raw/nifty_5min.csv` was inspected
read-only. It contains 36,769 rows, sorted unique timestamps, valid non-null
OHLC, five-minute aligned local timestamps, and numeric volume in every row
(all zeros). The CSV has no candle-quality field. Data spans 2024-12-09
through 2026-12-04. Per-date contiguous-run checks found 494 dates with
candles in the V1 decision window, 492 dates with at least 50 contiguous
five-minute candles, and a maximum contiguous run of 75. The latest source
date has 72 contiguous candles and its last candle in the V1 window is 15:10
IST. These are checks of the Python CSV, **not** the .NET SQL Server table.

### SQL Server and live provider availability

No MarketData SQL connection was configured in the inspected process
environment, appsettings, or an ASP.NET user-secrets store, so this audit could not query stored
`MarketCandles`. No SmartAPI credentials were configured in the inspected
environment or appsettings, so no authenticated candle fetch or live WebSocket
session was attempted. There is no actual SQL candle count, last SQL candle,
or provider response result to report. Stored data quality, gaps, duplicates,
and 50-candle readiness remain unverified for SQL Server.

### Code-path checks

- Historical SmartAPI candle rows include OHLCV; parser validation constructs
  UTC-aligned candles and groups duplicate timestamps. Parsed rows default to
  `DataQuality.Unknown`, which the Python adapter rejects. It does not
  indicate what zero index volume means.
- Live collector subscribes in LTP mode. Its binary parser creates ticks with
  null volume. One-minute candles persist null volume; 5-minute aggregation
  preserves null unless every component has volume. Rollup marks the 5-minute
  candle Complete when it has five finalized minute candles, even when those
  minute candles were Sparse (one tick); the Python request omits
  `ObservedTickCount`, so this completeness signal does not establish dense
  intrabar observation.
- Python rejects non-final/unverified candles, null volume, invalid OHLC,
  duplicate timestamps, stale/incomplete latest candles, gaps that leave fewer
  than 50 contiguous bars, missing latest feature rows, and timestamps outside
  13:20–15:20 IST.
- Sidecar, model bundle, estimator feature order, and classes were verified in
  Phase 4. The exact existing pipeline remains unchanged.

## Actual versus mocked results

**Actual live result:** not run; credentials and SQL connection were not
configured. No live status, probabilities, or latency is claimed.

**Mocked tests:** Python tests exercise volume rejection, finality/quality,
schema ordering, model health metadata, and mocked predictions. .NET tests
exercise request construction, exclusion of unfinished candles, HTTP timeout
propagation, and invalid probability rejection. These validate code behavior,
not provider availability or live prediction readiness.

## Prediction window and freshness

The V1 predictor accepts latest candle starts from 13:20 through 15:20 IST,
inclusive. A candle must be completed and no older than the configured
15-minute maximum. It also requires 50 consecutive five-minute bars and a
feature row at the latest timestamp. The history CSV has sufficient examples
on most dates, but cannot prove current live availability or SQL quality.
The unchanged model artifact is 495,709 bytes with SHA-256
`93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170`.

## Readiness gates before enabling

1. Inspect SQL candles read-only and confirm current-session 5-minute count,
   contiguity, duplicate count, OHLC checks, finality, quality, and timestamp
   alignment.
2. Establish a documented volume contract for NIFTY index training and live
   input; keep null rejection until evidence supports a safe representation.
3. Run an authenticated data-only session and record input candle timestamp,
   quality, model hash, Python response, and end-to-end latency. Do not infer
   volume from futures, ETF, or tick count.
4. Add prediction persistence only after reviewing the proposal in
   `Prediction_Persistence_Design.md`; do not apply the proposed migration
   automatically.

## Test results

- Python: 379 passed, 4 warnings, 163 subtests passed. Warnings include the
  existing scikit-learn 1.9.1/1.10.0 model deserialization warning and three
  existing scikit-learn deprecation warnings.
- .NET: 27 passed, 0 failed. Tests include mocked timeout and malformed
  probability response cases.
- The Python historical volume check read the existing CSV. All other
  adapter and service-path cases use mocks. No automated test contacted a
  broker or SQL Server.
