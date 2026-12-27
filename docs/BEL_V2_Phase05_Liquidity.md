# BEL V2 Phase 5 · Quote liquidity research

**OFFLINE_VERIFIED · LIVE_VALIDATION_PENDING** · 2026-12-27 IST. Phases 3 and 4 still require real packets. No Phase 6 work.

[Formulas](BEL_V2_Phase05_Formulas.md) · [Lifecycle](BEL_V2_Phase05_EventLifecycle.md) · [Performance](BEL_V2_Phase05_Performance.md) · [Live checklist](BEL_V2_Phase05_LiveValidation.md)

## Audit and design

```mermaid
flowchart TD
  A[Existing BEL socket] --> M[Mode 2 quote and candle volume]
  A --> B[Mode 3 bounded channel]
  B --> C[Single depth reader and validated book]
  C --> D[Phase 3 OBI and microprice]
  D --> E[Phase 4 queue changes and OFI dynamics]
  E --> F[Aligned snapshot and segment check]
  F --> G[Previous closed seconds and side measurements]
  G --> H[Absorption, stress, defence and divergence]
  H --> I[Bounded event state]
  I --> J[REST view]
  I --> K[Throttled MarketHub]
```

BelMarketDepthService owns the state lock, connection epoch and loss tracking. It already validates via SmartApiMarketDepthParser and computes OrderBookImbalanceResult before BelOrderFlowService.Accept. The new reader consumes that result and the immediate OFI Current snapshot before releasing the lock. It checks sequence, exchange and receipt times, prior sequence and exchange timestamp, best quotes, freshness and session continuity. Partial books clear references. A baseline alone does not produce a result. No competing reader, broker login, socket, instrument resolver, polling calculation, independent OBI or OFI implementation. Existing MarketDepthRollingWindow and OrderFlowStatisticsService stay intact. Their raw capacity limitations are reported separately.

## Configuration

BelV2:Liquidity is startup validated. Enabled and EnableSignalR default false. MinimumObservations 10, MinimumCoverage 0.80, WatchDropPercent 30, HighDropPercent 50, ExtremeDropPercent 70, HysteresisPercent 5, MinimumPersistenceMilliseconds 3000, CooldownSeconds 30, EventExpirySeconds 120, MaxHistory 256, PublishIntervalMilliseconds 1000, RollingWindowsSeconds [5,15,30,60,180,300]. WideningRatio 1.25, ExpansionRatio 1.5, ExtremeRatio 2.5, VacuumScore 4 and RapidQuotesPerSecond 10 are configurable. These are hypotheses only.

Bel:PaperTradingEnabled remains true. Bel:LiveEnabled, SmartApi:HostedCollectorEnabled, BelV2:MarketDepth:Enabled, BelV2:OrderFlow:Enabled and BelV2:Liquidity:Enabled remain false. No automated entries, NO_TRADE changes, probability output or inference calls.

## API and SignalR

Local Development Kestrel verification, actual HTTP GET prefix `/api/bel/v2/liquidity`. Swagger JSON exposed 20 V2 routes. Each measurement route returns a common synchronized view. Only /events includes terminal history.

| Suffix | HTTP | Contract |
|---|---:|---|
| base | 200 | status, latest, statistics, activeEvents, history |
| /latest | 200 | latest.snapshot with exchange, receipt and availability UTC |
| /disappearance | 200 | latest.snapshot.bid and ask, window drop percentages |
| /replenishment | 200 | each side's replenishment |
| /absorption | 200 | latest.buying and selling, timeline and evidence |
| /vacuum | 200 | latest.classification, severityScore, conditions and conflicts |
| /divergence | 200 | latest.divergences |
| /events | 200 | activeEvents and bounded terminal history |
| /status | 200 | flat LiquidityStatus including diagnostics |

Observed base response:

```json
{"status":{"symbol":"BEL","collectorStatus":"DISABLED","dataQuality":"UNAVAILABLE","missingDataReason":"DISABLED","dataAgeMilliseconds":null,"diagnostics":{"processed":0,"discontinuities":0,"evictedObservations":0,"queueDrops":0,"processingErrors":0,"averageProcessingMicroseconds":null,"lastReset":null,"eventsCreated":0,"suppressedDuplicates":0,"historyEvictions":0},"researchOnly":true},"latest":null,"statistics":[],"activeEvents":[],"history":[]}
```

All five depth and six flow routes returned 200. Latest NIFTY FiveMinute, BEL OneMinute, NIFTY history, BEL history for 2026-12-24, paper signals, performance and coverage returned 200. Paper latest returned 204 on empty journal. No 500. Temporary server stopped.

MarketHub BEL group messages BelLiquidityUpdated and BelLiquidityChanged carry the current view without history. BelLiquidityStatusChanged carries status. BelLiquidityVacuumDetected, BelLiquidityReplenished, BelAbsorptionDetected and BelLiquidityEventResolved carry individual event versions. Timer sampling is disabled by default. No Angular changes.

## Offline evidence

- dotnet restore NseMcpApi.slnx -p:NuGetAudit=true succeeded. dotnet build NseMcpApi.slnx --configuration Release --no-restore succeeded with zero errors and warnings. Temporary BaseOutputPath used. dotnet test NseMcpApi.slnx -c Release --no-build passed 223/223, no skips. Includes 27 added cases, existing SQL probes, pre-populated isolated ten-row rehearsal, candle volume and EF model snapshot checks. No fixture insertion in the main database.
- Synthetic 100,000 → 30,000 bid produced 70% EXTREME, 200,000 → 80,000 ask produced 60% HIGH after persistence. 100,000 → 20,000 → 80,000 restored 60,000 or 75% of loss. Both quote absorption directions progressed to strengthening and failure. Tests also cover defence and reclaim, changing ranks, zero denominators, stale invalidation, overflow, reconnect, chronology, mismatched flow, hysteresis, bounded history, prior medians, divergence, throttling, immutable past records and capacity. No predictive accuracy evaluation.
- SQL Express NiftyMarketData before and after 82,228 candles, 12 predictions, zero paper rows, six migration records. No schema change. SHA-256 for all five serving models matched the [baseline](BEL_V2_Architecture_Audit.md) before and after. No datasets or models touched.

## Open issue SEC-05 · Test dependency maintenance

dotnet list NseMcpApi.slnx package --vulnerable --include-transitive completed with no connectivity failure. No findings reported for API, Domain, Application or Infrastructure. Two high-severity transitive test advisories remain open. dotnet nuget why on NiftyPrediction.Tests.csproj found direct xunit 2.5.3 → xunit.assert or xunit.core → extensibility.core / extensibility.execution → NETStandard.Library 1.6.1. That library resolves [System.Net.Http 4.3.0](https://github.com/advisories/GHSA-7jgj-8wvc-jh57) and [System.Text.RegularExpressions 4.3.0](https://github.com/advisories/GHSA-cmhx-cq75-c4mj). The regex dependency also passes through System.Xml.ReaderWriter 4.3.0, including via System.Xml.XDocument 4.3.0.

Prefer a compatible xUnit v2 update with matching runner that eliminates legacy dependency paths. Alternatively evaluate explicit test-project references at least 4.3.4 and 4.3.1 respectively for these advisories. Check actual resolved assets, framework unification, restore, both dependency trees, the full suite and vulnerability audit before closing. No dependency changes or suppressions in Phase 5.

## Files

Added backend/NiftyPrediction.Domain/Liquidity.cs and backend/NiftyPrediction.Application/{Liquidity,LiquidityStatistics,LiquiditySide,LiquidityCalculator,LiquidityEvidence,LiquidityEvents,BelLiquidityDetectionService}.cs. Added backend/NiftyPrediction.Tests/{BelLiquidityTests,BelLiquidityBenchmark}.cs, nifty/Controllers/BelLiquidityController.cs and nifty/Hubs/BelLiquidityPublisher.cs. Extended application OrderFlow.cs and BelOrderFlowService.cs, infrastructure BelMarketDepthService.cs, nifty/Program.cs and nifty/appsettings.Development.json. Five Phase05 documents plus permanent tracker and roadmap.
