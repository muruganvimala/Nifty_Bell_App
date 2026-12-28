# Phase 10 | BEL breakout and trap research | 2026-12-28

**OFFLINE_VERIFIED** for historical HTTP replay and isolated integration. **LIVE_VALIDATION_PENDING** and **DATA_COLLECTION_REQUIRED** for prospective evidence. Preserve NO_TRADE. [Evaluation](BEL_V2_Phase10_HistoricalEvaluation.md) and [live checklist](BEL_V2_Phase10_LiveValidation.md).

## Inputs and clocks

The existing five-minute BelPressure pattern remains unchanged. BelMovementService passes the preceding ten-bar support/resistance, first 15-minute range, previous close and measured volume internally through a JSON-ignored property. Previous-session levels require the complete preceding configured session. Use the existing Phase 7 warm-up and Phase 8 continuous minute prefix. Reuse Phase 9 high/low reconstruction and Phase 8 freshness checks. No extra collector or inference call.

BelBreakoutTrapService maintains one track per direction and threshold definition. The prior close must be on the original side. A wick or close can breach. Select the outermost crossed level, preferring opening then previous session then rolling on ties. Freeze level, prior ATR, threshold, entry close and breach evidence. The ATR track uses 0.5 preceding ATR14 for breach and 1.5 for outcome. The percentage track uses 0.05% and 0.15% of the frozen level. Overlapping definitions are separate experiments.

BreachUtc is the completed bar end. DetectedUtc is when the tracker observes it. First risk, retest, confirmation and invalidation have separate decision timestamps. SQL_CLOSE_PROXY uses bar end for missing historical receipt and creation times. A later observation cannot rewrite an earlier snapshot.

## States and evidence

- BREAKOUT_CANDIDATE or BREAKDOWN_CANDIDATE starts on breach. A later candle overlapping a band of half the breach distance on either side is a retest.
- Score votes use the direction of the breach. Price sums closing beyond the level (+1, otherwise −1), close position in the direction of the breach (≥0.7 or <0.5), rejection wick / absolute body (<0.5 or ≥1), and volume / prior 20-bar mean (≥1.5 or <1). Undefined ratios stay null. Technical votes use VWAP side, EMA9 versus EMA20 and three-minute momentum. Market uses broad and sector directions. Regime uses trend alignment. Neutral or missing observations abstain. Sector divergence is recorded.
- Combined adds these votes and optional fresh signed OBI5, normalized OFI, opposing depth loss, replenishment, absorption and futures buildup evidence. These are signed counts. No probability calibration or model change.
- BULL_TRAP_RISK or BEAR_TRAP_RISK latches on a close through the opposite band or combined score ≤−2. BULL_TRAP_CONFIRMED or BEAR_TRAP_CONFIRMED requires two consecutive opposite closes beyond the band and invalidates the original breach. Confirmation can occur without a retest.
- GENUINE_BREAKOUT_CONFIRMED or GENUINE_BREAKDOWN_CONFIRMED requires two consecutive same-side closes beyond the band, the current close at least the target distance beyond the frozen level, breach relative volume ≥1.5 and technical score ≥2. If the confirming bar touches the band, require lower volume than the breach bar. This describes observed persistence, not a guaranteed future move.
- Expire unresolved tracks after 15 minutes or at session close. Closure starts a three-minute same-track cooldown. Discontinuity or invalid data clears tracking. Repeated or unordered observations are rejected. NO_BREAKOUT, INSUFFICIENT_DATA and UNAVAILABLE cover absent or invalid evidence. MULTIPLE is an envelope for concurrent tracks. Inspect each event state.

## Integration and verification

GET /api/bel/v2/traps and /latest return the latest observation. /history returns rows, /events returns changes, /performance describes mature terminal outcomes for all breaches, and /status exposes effective gates. Supply ?asOfUtc=2026-12-24T07:17:00Z for 12:47 IST. The offline study purges overlaps and thus uses fewer breaches than /performance.

All 64 Swagger paths including the previous 58 returned 200 on the Historical host. The host was stopped. Release restore and build succeeded with zero warnings/errors. All 290 .NET tests passed including EF snapshot checks, SQL and preseeded rehearsal checks. Python passed 452 tests and 163 subtests including physical fixture readback. The NuGet audit found no known vulnerable packages in five projects including transitives. No frontend changes.

The 223 Python data and model files matched their prior SHA-256 values. Before/after read-only SQL counts were 82,228 candles, 12 prediction histories, zero paper signals and six migrations. No migration, authenticated provider call, trade, model training or threshold change to existing systems.

## Files

- Added backend/NiftyPrediction.Domain/BelTrap.cs, Application/BelBreakoutTrapService.cs and Tests/BelTrapTests.cs in their respective NiftyPrediction projects. Extended Domain/BelMovement.cs, Application/BelMovementService.cs and Infrastructure/ParquetFiles.cs.
- Added nifty/Controllers/BelTrapController.cs and nifty/Hubs/BelTrapPublisher.cs. Updated Hubs/BelMovementPublisher.cs, Program.cs and appsettings.Development.json.
- Python added src/bel_v2/traps/{__init__,collect,evaluate}.py and tests/test_bel_traps.py. Extended src/bel_v2/archive_reader.py.
- Three Phase10 reports, three result tables, progress tracker and roadmap.
