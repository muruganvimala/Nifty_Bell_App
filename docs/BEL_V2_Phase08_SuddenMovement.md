# BEL Advanced Prediction V2 | Phase 8 | 28 December 2026

**OFFLINE_VERIFIED** for historical research and synthetic integration. **LIVE_VALIDATION_PENDING** for automatic observation. **DATA_COLLECTION_REQUIRED** for advanced evidence. No deployment, trading, paper entries or Phase 9 changes.

## Audit and design

- Existing five-minute direction and risk boosters still run on their original features. Only the frozen risk output enters the offline fall comparison. BEL-EARLY-1M-V1 A/B use their existing artifact checks and extractors. Existing BelEarlyWarningService scores are read through the historical API. BelPressureEngine supplies snapshots including RSI and prior ATR.
- BelMarketRegimeService supplies the calendar-checked minute prefix, synchronized five-minute index returns, trend, volatility, structure and transitions. The failed Phase 7 direction gate remains disabled. Trend can add one research point. Neither engine can veto an existing model.
- Separate BelSuddenFallCalculator and BelSuddenRiseCalculator use a shared signed implementation. BelSuddenFallV2Service and BelSuddenRiseV2Service own independent event trackers. BelMovementService replays one bounded session and optionally joins earlier complete sessions. There is no call into a broker, order service, paper entry point, prediction scheduler or model writer.
- The Phase 6A finalized-minute path through BelRegimePublisher optionally feeds BelMovementPublisher on its background worker. Phase 3–6 context is read from the same observation and checked again at decision time. The receiver does not run the new research calculation. The existing market archive stores lifecycle and diagnostic records. See [live checks](BEL_V2_Phase08_LiveValidation.md).
- Explicit event rules, diagnostic stages and ex-post labels are separated in [definitions](BEL_V2_Phase08_EventDefinitions.md) and [features](BEL_V2_Phase08_IndicatorFormulas.md). See [results](BEL_V2_Phase08_HistoricalEvaluation.md) and [24 December](BEL_V2_Phase08_CaseStudy_20261224.md).

## API

The following GETs under /api/bel/v2 returned 200. All 45 earlier paths also remained present and returned 200 in Historical mode. Swagger now lists 52. Unavailable responses do not prove instrument entitlement. Example replay query is /api/bel/v2/movements/history?asOfUtc=2026-12-24T08:30:00Z.

Path | Payload
---|---
sudden-fall, sudden-rise | Direction, stage, research score, conditions, state, timing, quality and availability
movements/latest | Last observation with both directions or unavailable
movements/history | Chronological historical session or in-process live buffer
movements/events | Lifecycle transitions, never ex-post labels
movements/performance | Only matured terminal returns of newly emitted warnings at four horizons using configured Confirm
movements/status | Effective switches, thresholds, drop count and version

Omit asOfUtc for the latest available data. Supply a UTC cutoff for historical SQL reconstruction. The performance route describes the returned history. The walk-forward and event comparisons are offline outputs.

## Release evidence

Build succeeded with zero errors and warnings. All 278 .NET tests passed with the existing read-only SQL and preseeded isolated rehearsal configuration. Python passed 444 tests plus 163 subtests with all archive fixture roots supplied. The frontend did not change. No Angular suite was required for this backend phase.

The 223 existing files under Python data and models retained identical SHA-256 values. SQL before and after had 82,228 candles, 12 prediction histories, zero paper signals and six migrations. These are count checks. The work used read-only production queries. No migration, authenticated feed, execution or model training was performed. Local HTTP hosts stopped after testing.

## File inventory

- backend/NiftyPrediction.Domain added BelMovement.cs and extended BelDerivatives.cs with optional depth context.
- backend/NiftyPrediction.Application added BelSuddenMovement.cs and BelMovementService.cs.
- backend/NiftyPrediction.Infrastructure extended BelMarketDepthService.cs, ArchiveMapping.cs and ParquetFiles.cs.
- nifty added Controllers/BelMovementController.cs and Hubs/BelMovementPublisher.cs. Updated Hubs/BelRegimePublisher.cs, Program.cs and appsettings.Development.json.
- backend/NiftyPrediction.Tests added BelMovementTests.cs.
- Python added src/bel_v2/movement/{__init__,collect,inputs,labels,evaluate}.py and tests/test_bel_movement.py. Updated src/bel_v2/archive_reader.py.
- Six Phase08 reports, four compressed result tables, tracker and roadmap. Existing uncommitted Phase 7 work was preserved.

## Offline reproduction

Use the existing Python environment with secure read-only SQL_CONNECTION_STRING and a loopback Historical host on port 53847. Disable live collectors. Use fresh empty work and destination directories, with the destination path initially absent. The collector reads only historical GETs. Reusing a work directory can reuse its cached frame.

```powershell
python -m src.bel_v2.movement.collect $work
python -m src.bel_v2.movement.evaluate $work $destination
```

The date and count checks deliberately bind this research run to the audited snapshot. Partition new unseen sessions separately.
