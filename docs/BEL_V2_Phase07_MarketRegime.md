# BEL market regime | Phase 7 | 2026-12-28

**OFFLINE_VERIFIED** for historical calculations and isolated integration tests. **LIVE_VALIDATION_PENDING** for observation. **DATA_COLLECTION_REQUIRED** for real microstructure, derivatives and prospective utility. The research result never changes an order, prediction, scheduler, paper signal, probability or NO_TRADE decision.

## Architecture and reuse

1. The existing market repository and NSE calendar supply completed BEL minutes and synchronized index candles. The pressure engine already used by BEL analytics provides session snapshots. Existing NIFTY features, BEL early warnings and five-minute model inputs have different contracts and remain separate.
2. BelMarketRegimeService bounds reads by UTC decision time. BelMarketRegimeCalculator produces an immutable BEL-REGIME-1 result per scheduled minute. BelRegimeTransitionService tracks each dimension independently. Responses distinguish raw candidates from confirmed states, with evidence, conflicts, reasons, quality, group coverage and source.
3. Historical HTTP reads require no collector. In the optional live path, a finalized inserted BEL minute sends its end time through a bounded eight-item queue to BelRegimePublisher. That worker reads the session, attaches available Phase 3–6 observations, tracks live confirmations separately, and can archive and notify. This keeps new regime calculation and network publication off the receive loop. The last 375 observations are in process memory.
4. Historical research consumes the same HTTP history and checks closes against SQL. Frozen model comparisons use existing Python BEL features, labels and artifacts. The clustering experiments are offline only.

## HTTP verification

All seven GET paths under /api/bel/v2/regime returned HTTP 200 on the local Historical host. Swagger exposed 45 BEL V2 paths including these seven. Example query for data routes is ?asOfUtc=2026-12-24T08:30:00Z. Omit the cutoff for the latest stored session in Historical mode or observations in Live mode.

Suffix | Meaning
---|---
(base), /latest | Latest state envelope or explicit unavailable/disabled result
/history | Session rows including warm-up and invalid-prefix markers
/transitions | Confirmed transitions with evidence and prior duration
/features | Feature values, optional context and availability
/performance | Descriptive session counts, changes and mature five-minute outcomes
/status | Effective switches, version, warm-up, persistence, worker state and drops

Live history is process-local and bounded. Explicit asOfUtc selects SQL replay even in the live profile. A historical replay cannot recreate original arrival order. See [formulas](BEL_V2_Phase07_IndicatorFormulas.md), [experiments](BEL_V2_Phase07_StatisticalModels.md), [evaluation](BEL_V2_Phase07_HistoricalEvaluation.md) and [live checks](BEL_V2_Phase07_LiveValidation.md).

## Implementation inventory

Paths within backend use the NiftyPrediction project prefix.

- Domain/BelRegime.cs and Application/BelRegimeTransitionService.cs define contracts, options and transitions. Added Application/BelMarketRegimeCalculator.cs, Application/BelMarketRegimeService.cs and Tests/BelRegimeTests.cs.
- Updated Domain/Archive.cs and Infrastructure/{ArchiveMapping,ArchiveReplay,ParquetArchiveBackgroundWorker,ParquetFiles,ObservationSignals,BelLiveCollector}.cs.
- Added nifty/Controllers/BelRegimeController.cs and nifty/Hubs/BelRegimePublisher.cs. Updated nifty/Program.cs and nifty/appsettings.Development.json.
- Python added src/bel_v2/regime/{__init__,models,evaluate,change}.py and tests/test_bel_regime.py. Updated src/bel_v2/archive_reader.py. New numerical results are confined to models/bel_v2_regime_experiments/R01.
- Five Phase07 documents, implementation progress and development roadmap. No Angular changes.

## Verification record

Solution restore and Release build succeeded with zero build warnings and errors. All 273 .NET tests passed, including EF snapshot checks, trend directions, sideways, compression, shocks, consolidation, recovery, transient reversal, gaps, session resets, stale or absent context, future exclusion, API, throttling and physical archive tests. Python passed 439 tests plus 163 subtests including filtering, replay and readback. Angular verification was conditional on frontend changes and was skipped. The first NuGet transitive vulnerability listing timed out. A successful retry reported no known vulnerable packages for all five projects from the configured sources.

All 218 existing files under Python data and models retained their SHA-256 values. The five serving artifacts also matched the architecture audit. Five new experiment files were added. NiftyMarketData counts before and after were 82,228 candles, 12 predictions, zero paper signals and six migration records. Counts check cardinality only. No production data writes, migrations, authenticated provider calls, trading or live collection were performed. No Phase 8 work was started.
