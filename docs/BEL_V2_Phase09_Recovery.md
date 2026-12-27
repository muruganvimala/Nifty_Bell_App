# Phase 9 | BEL recovery and base formation | 28 December 2026

**OFFLINE_VERIFIED** for historical research and isolated integration. Preserve NO_TRADE. No model, scheduler decision, journal decision, trading path or database schema changed. See [evaluation](BEL_V2_Phase09_HistoricalEvaluation.md) and [live checklist](BEL_V2_Phase09_LiveValidation.md).

## Integration and rules

- The existing pressure and regime snapshots and the Phase 8 movement pipeline supply completed BEL minutes, RSI, EMA9, VWAP, context, price geometry and fresh optional feeds. Reconstruct each low and high from the close, signed body and wicks. The existing collector and its bounded worker remain the only upstream. A new tracker runs per historical request and one sequential tracker per live host.
- BelRecoveryDetectionService needs six consecutive usable Phase 8 observations. Compare current close to the maximum of up to 30 prior closes. Trigger at a 0.50% loss, three prior ATR14 or either (default). Freeze peak, initial loss, prior ATR and previously observed support. Track the lowest low since trigger. No future pivot is involved. A decline can be measured from a shorter history during initialization.
- BelBaseFormationService uses the last five bars. A base candidate needs a span ≤2.5 prior ATR, two lows within 0.4 ATR of the minimum, close above that minimum and three-minute return above −0.15%. Suppress while falling. Confirm after two consecutive candidates, allowing one weak observation before clearing. Base timestamps record the first occurrence in the decline episode.
- Exhaustion evidence includes lower wick ≥ the larger of absolute body and 0.3 ATR, easing one-minute returns with falling volume or nonnegative body, and a lower low with RSI at least three points above the prior ten-bar trough RSI. These are proxies. A negative minute with three-minute return below −0.15% or a floor breach indicates continuation.
- Price evidence requires a higher low with exhaustion, a forming base or a cross back above frozen support. Technical evidence includes RSI rising to at least 40, close above rising EMA9, bullish divergence or VWAP reclaim. Additional confirmation can come from broad or sector strength, recovery regime or uptrend, persistent bid replenishment, positive normalized OFI, buying absorption or fresh futures short covering. Missing advanced inputs remain null.
- EARLY_RECOVERY requires two consecutive combined observations before a 0.30% bounce from the running low. Combined requires price, technical and at least one of market, regime, advanced evidence or base formation. RECOVERY_CONFIRMED requires two consecutive observations at or above that bounce with EMA recovery and no continued selling. Confirmation can occur without a warning. After a warning, base confirmation or recovery confirmation, closing more than 0.25 initial ATR below the previous floor gives FAILED_RECOVERY. Reset after failure, a gap, invalid input, session rollover or a 45-minute timeout. Reject duplicate and nonmonotonic times. First warning and confirmation timestamps stay fixed. A displayed state is not a fresh alert.
- The source, eligibility, observation, availability and decision clocks travel with the result. SQL_CLOSE_PROXY assumes availability at the completed bar end. Original feed arrivals are unknown. Live receipt and calculation latency still need measurement.

## GET contracts

All six routes below and the 52 previous BEL V2 paths returned HTTP 200 on the local Historical host. Supply a UTC asOfUtc for replay, e.g. /api/bel/v2/recovery?asOfUtc=2026-12-24T09:05:00Z. Omit it for latest historical data or live memory according to the selected profile.

Under /api/bel/v2 | Response
---|---
recovery | Latest state and full evidence
base-formation | Base, timestamps and support evidence
recovery/events | State or base changes only
recovery/history | Session series, optionally mode=Percent or mode=Atr with an explicit cutoff
recovery/performance | Mature terminal returns from first warnings, 3/5/10/15 minutes, within returned eligible history
recovery/status | Configuration, version, effective live switch and drops

The offline evaluator uses independent validated SQL outcomes even across detector resets. The API uses the available session buffer and requires valid intervening observations. It can therefore have fewer mature windows.

## Change and verification record

Added Domain/BelRecovery.cs, Application/BelRecoveryDetectionService.cs, Tests/BelRecoveryTests.cs under backend/NiftyPrediction.*, nifty/Controllers/BelRecoveryController.cs and nifty/Hubs/BelRecoveryPublisher.cs. Extended Infrastructure/ParquetFiles.cs, nifty/Hubs/BelMovementPublisher.cs, Program.cs and appsettings.Development.json. Python added src/bel_v2/recovery/{__init__,collect,evaluate}.py and tests/test_bel_recovery.py and extended src/bel_v2/archive_reader.py. Reports, results and the two permanent trackers are under docs.

Restore and Release build succeeded with zero warnings/errors. All 283 .NET tests passed with SQL checks enabled, including EF snapshot assertions. Python passed 448 tests and 163 subtests. Early test runs exposed a shared fixture initialization-order error and a missing synthetic field. Both fixtures were corrected before complete reruns. The first NuGet audit timed out. The successful retry listed no known vulnerable packages across five projects including transitive dependencies. Angular was unchanged.

Before and after, the 223 existing files under Python data and models matched by SHA-256. NiftyMarketData retained 82,228 candles, 12 prediction records, zero paper signals and six migration entries. These were read-only count and candle concordance checks. No authenticated provider calls, new training, orders or migrations. The local test API was stopped.
