# BEL V2 Phase 6 · Derivatives research

27 December 2026 IST · Offline only. No entitlement assumed. NO_TRADE and existing prediction contracts remain unchanged.

## Audit and architecture

The existing BelUniverse parsed NSE cash and indexes. BelLiveCollector owned Mode 2 and optional cash Snap Quote on one connection. BelQuoteDecoder handled cumulative volume deltas for the equity. SmartApiMarketDepthParser provided five-level packet validation. Prior depth, OFI and liquidity measurements were accessible through the shared depth service. Phase 5A already supplied the background writer, manifests, replay and Python reader. Python src/angel/derivatives_data.py contains NIFTY futures/OI research including historical and quote support. It remains independent. The audit found no existing equivalent BEL NFO chain, expiry-specific PCR, futures positioning, basis, IV surface or derivatives archive. No duplicate login, socket or independent master download was introduced.

1. The shared universe supplies [contract metadata](BEL_V2_Phase06_ContractResolution.md). The existing timer sends changes on the BEL socket.
2. The receive loop routes exchange 2 packets before NSE depth. The existing Mode 2 tick provides spot once. An independent bounded channel accepts without waiting for calculations, archive or notifications. The single reader validates packet identity, session, chronology and freshness. Offsets 123 and 131 carry last-trade time and absolute OI. Negative OI maps to null. Zero remains observable pending provider verification.
3. The research tape maintains per-contract histories. Cash depth, flow and liquidity are captured under the existing lock with matching exchange timestamp and sequence. The conservative context availability clock must be no later than decision time. Reconnect or overflow changes epoch and clears intraday history. Inspect loss counts before analysis.
4. [Futures](BEL_V2_Phase06_FuturesFormulas.md) and [chain features](BEL_V2_Phase06_OptionsAnalysis.md) are computed independently of model inference. Divergence combines the front chain with the current future. API responses and throttled SignalR notifications use the latest snapshot. [Parquet](BEL_V2_Phase06_ArchiveSchema.md) retains observations separately from features.
5. Review [provider evidence](BEL_V2_Phase06_ProviderCapabilities.md) and [the live gate](BEL_V2_Phase06_LiveValidation.md) first. No training, dashboard changes or trading.

## Configuration

BelV2:Derivatives defaults to Enabled=false, EnableFutures=true, EnableOptions=true, IncludeNextFuture=true, IncludeNextExpiry=false, EnableGreeks=false, EnableSignalR=false, EnableArchive=false. Settings bind to DerivativeOptions with startup validation for counts, budgets, timeouts, price and OI thresholds and distinct windows. Defaults include QueueCapacity 2048, TokenBudget 100, StrikeCountEachSide 5, HysteresisSteps 1, SubscriptionSeconds 5, PublishMilliseconds 1000, MasterMinutes 60 and windows 1/5/15/30. The hosted and BEL live switches, market depth, order flow, liquidity and archive remained disabled. PaperTradingEnabled remains true in Development. The provider adapter requires a separately timestamped payload, with no automated Greek polling.

## GET surface and notifications

Under /api/bel/v2/derivatives, use the base path, /status, /contracts, /futures, /futures/positioning, /options-chain, /open-interest, /pcr, /volatility, /divergence and /coverage. For contract-specific views supply optional expiry as YYYY-MM-DD. Base and divergence are front views. Swagger is /swagger/bel-v2/swagger.json. The response includes status, dataQuality, observationUtc, measurement, missingDataReason, diagnostics, expiry, coverage, researchOnly, symbol, source and featureVersion. DISABLED and UNAVAILABLE return HTTP 200 with null measurement. Inspect quote ages, reference clocks, per-leg coverage and component quality even if a snapshot is present.

MarketHub BEL group messages include symbol, decisionUtc, researchOnly and value. BelFuturesUpdated, BelOptionsChainUpdated, BelOpenInterestUpdated and BelPCRUpdated report snapshots. BelImpliedVolatilityUpdated requires eligible IV. BelDerivativesPositioningChanged and BelDerivativesStatusChanged announce changes. BelDerivativesDivergenceDetected requires observed conditions. Only UI delivery is rate-limited. No replay of missed UI transitions is promised.

## Offline evidence

- Release solution build with audited restore succeeded with zero build warnings and errors. All 256 .NET tests passed in 4.1083 minutes. Python passed 434 tests and 163 subtests. Both derivative interoperability tests passed again against the final build fixture. Test summary recorded in the [tracker](BEL_V2_Implementation_Progress.md).
- Actual local Development Kestrel run with all collectors disabled. Swagger registered 37 V2 paths. All 11 derivatives GETs gave 200 DISABLED, researchOnly true and null measurement. The existing 5 book, 6 OFI, 9 liquidity and 6 archive GETs returned 200. NIFTY FiveMinute and BEL OneMinute candle list and latest returned 200. Both prediction histories returned 200, with 2026-12-24 for BEL. Paper signals, performance and coverage returned 200, latest returned 204. Total 46 HTTP 200 and one 204. No HTTP 500. Temporary host stopped.
- Standalone synthetic burst of 40 rounds × 25 inputs (spot, two futures, 22 option legs). 1,000 accepted at 2,113.8 observations/s. Amortized processing time 473.09 microseconds per observation including channel drain, excluding disk flush. Peak queue 999/2,048 (48.8%), process working set 356.1 MiB after readback. No rejected observations, intake drops or archive drops. Depth, OFI and liquidity all reached sequence 40 concurrently. Total Zstd file size 360,095 bytes. The existing separate 301,000-depth-packet archive run also had zero lost or failed writes. The final full-suite rerun processed 1,504.1 observations/s at 664.83 microseconds amortized, a 1,000/2,048 peak, 529.7 MiB process working set and 358,965 file bytes. Zero drops. Short bursts and synthetic clocks cannot establish sustained throughput, tail latency or real market reliability.
- SQL read-only checks before and after returned 82,228 candles, 12 predictions, zero paper signals and six migrations. No migration, production SQL writes or existing archive updates. SHA-256 comparisons matched all 218 Python data and model files and the five serving baselines.
- NuGet transitive audit completed on retry after a timeout. No newly introduced packages or findings. SEC-05 remains open, both High and test-only, [System.Net.Http 4.3.0](https://github.com/advisories/GHSA-7jgj-8wvc-jh57) and [System.Text.RegularExpressions 4.3.0](https://github.com/advisories/GHSA-cmhx-cq75-c4mj). No suppression.

## Change inventory

Paths below are relative to the existing projects. All named .NET classes are in .cs files.

| Area | Added | Extended |
|---|---|---|
| backend/NiftyPrediction.Domain | BelDerivatives | Archive |
| backend/NiftyPrediction.Application | Derivatives, BelFuturesService, BelOptionsChainService | — |
| backend/NiftyPrediction.Infrastructure | BelDerivativeInstrumentResolver, BelDerivativesService, BelProviderGreeks | BelUniverse, BelLiveCollector, SmartApiMarketDepthParser, BelMarketDepthService, ArchiveMapping, ArchiveReplay, ParquetFiles, ParquetArchiveBackgroundWorker |
| nifty | Controllers/BelDerivativesController, Hubs/BelDerivativesPublisher | Program, appsettings.Development.json |
| backend/NiftyPrediction.Tests | BelDerivativeTests | — |
| NiftyLightGBM_App | tests/test_bel_v2_derivatives.py | src/bel_v2/archive_reader.py |
| docs | This report and six linked Phase06 documents | BEL_V2_Implementation_Progress.md and BEL_V2_Development_Roadmap.md |
