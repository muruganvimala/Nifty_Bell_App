# BEL V2 Phase 4 · Order-flow imbalance

**OFFLINE_VERIFIED · LIVE_VALIDATION_PENDING** · 2026-12-27 IST. Research only. No Phase 5 implementation. [Formulas and fixtures](BEL_V2_Phase04_Formulas.md) · [Performance](BEL_V2_Phase04_Performance.md) · [Live checklist](BEL_V2_Phase04_LiveValidation.md).

## Architecture and audit

```mermaid
flowchart TD
  S[Existing BEL socket] --> Q[Mode 2 BelQuoteDecoder]
  Q --> C[MarketTick and candles]
  S --> B[Mode 3 bounded channel]
  B --> P[Single reader and SmartApiMarketDepthParser]
  P --> D[BelMarketDepthService under state lock]
  D --> O[Book cache and OBI]
  D --> F[BelOrderFlowService.Accept]
  F --> A[Price matching, acceleration and six rolling windows]
  A --> V[Current research view]
  V --> R[GET endpoints]
  V --> H[Throttled MarketHub publisher]
```

BelLiveCollector already owns the authenticated connection, heartbeat, reconnect and BEL resolution. No second socket, parser, resolver or channel reader. The [Phase 3 parser](BEL_V2_Phase03_BinaryPacketMapping.md) verifies NSE cash packets, timestamps, side flags and strict bid-descending / ask-ascending order. It rejects crossed or locked books. Duplicates and reordered packets are ignored and counted before OFI. All accepted books reach Accept before the lock is released. Partial books reset flow. This avoids sampling from the UI cache. Cancellation and shutdown use the existing depth worker and a cancellable publisher timer.

The first complete book establishes the baseline. Lost frames invalidate the view immediately via the upstream loss counter. The reader discards queued pre-loss frames, clears state and re-baselines. Invalid input, stale frames, sequence or clock discontinuity, subscription changes, disconnect, session transitions and exceptions reset affected state. Raw measurements can be available during classification warm-up. No latest measurement survives stale or unavailable status. Counters include accepted books, comparisons, reset reason, OFI errors and timing, upstream gaps, dropped writes, duplicates, reordering and reconnects. A sequence jump does not establish actual exchange packet loss.

## Settings

BelV2:OrderFlow is bound and validated in Program.cs. Enabled and EnableSignalR both default false. MinimumObservations 10, MinimumCoverage 0.80, MaximumSnapshotGapMilliseconds 3000, RollingWindowsSeconds [5,15,30,60,180,300], MaxObservationsPerWindow 30000, PublishIntervalMilliseconds 1000, FlowThreshold 0.25, StrongThreshold 0.60, SustainedSeconds 3 and Weights [1,.8,.6,.4,.2] are configurable. Windows must be unique, positive and increasing. The shortest drives classification. Phase 3 freshness still applies.

Bel:PaperTradingEnabled remains true. Bel:LiveEnabled, SmartApi:HostedCollectorEnabled and BelV2:MarketDepth:Enabled remain false. OFI cannot enable any collector, start a trade, enter the paper journal, change NO_TRADE or call a model.

## HTTP and SignalR

Actual local Development verification with collectors disabled. GET prefix `/api/bel/v2/order-flow`. All responses JSON. Swagger at `/swagger/bel-v2/swagger.json` contained 11 depth and flow routes.

| Suffix | HTTP | Contract |
|---|---:|---|
| base | 200 | FlowView containing status, latest and statistics |
| /latest | 200 | Same envelope, latest.flow contains contributions and matched measures |
| /statistics | 200 | Same envelope, statistics array by window |
| /acceleration | 200 | Same envelope, latest.dynamics |
| /divergence | 200 | Same envelope, latest.dynamics.divergenceCandidates |
| /status | 200 | Flat FlowStatus only |

Observed base response:

```json
{"status":{"symbol":"BEL","collectorStatus":"DISABLED","dataQuality":"UNAVAILABLE","featureAvailable":false,"dataAgeMilliseconds":null,"classification":"UNAVAILABLE","classificationTimestampUtc":null,"reason":"DISABLED","triggeredConditions":[],"conflictingMeasurements":[],"diagnostics":{"acceptedSnapshots":0,"comparisons":0,"resets":0,"lastReset":null,"processingErrors":0,"averageProcessingMicroseconds":null,"droppedPackets":0,"gaps":0,"duplicates":0,"outOfOrder":0,"reconnects":0},"researchOnly":true},"latest":null,"statistics":[]}
```

All five Phase 3 routes, NIFTY five-minute and BEL one-minute latest candles, NIFTY history and BEL history with tradingDate=2026-12-24 returned 200. Omitting BEL tradingDate initially returned the documented controller validation 400. Paper signals, performance and coverage returned 200. Latest returned 204 on an empty journal. No HTTP 500. Temporary processes stopped.

The existing MarketHub BEL group receives BelOrderFlowUpdated (FlowView), BelOrderFlowClassificationChanged and BelOrderFlowStatusChanged (FlowStatus) when publishing is explicitly enabled. State is sampled at the configured cadence. Intermediate UI transitions may be coalesced. Refresh from REST on reconnect, clear on unavailable or stale. No Angular changes.

## Verification and scope

- dotnet restore NseMcpApi.slnx -p:NuGetAudit=true succeeded. Release build with --no-restore succeeded with 0 warnings and 0 errors. Temporary BaseOutputPath protected tracked binaries.
- Full dotnet test NseMcpApi.slnx -c Release --no-build passed 196/196, zero failed or skipped. Initial run without SQL opt-ins skipped five tests. Final run included read-only SQL tests and the existing ten-row isolated rehearsal after verifying its count. 166 earlier cases plus 30 new cases. Includes EF HasPendingModelChanges false, packet rejection, reconnect, mathematical fixtures, capacity, causal Z, divergence, mode isolation, controller, throttling and synthetic benchmarks.
- dotnet list NseMcpApi.slnx package --vulnerable --include-transitive completed without connectivity errors. No findings for the API or three core projects. Two high-severity advisories in the test dependency graph, [System.Net.Http 4.3.0](https://github.com/advisories/GHSA-7jgj-8wvc-jh57) and [System.Text.RegularExpressions 4.3.0](https://github.com/advisories/GHSA-cmhx-cq75-c4mj). Review test dependency upgrades separately. No package versions changed.
- SQL Express NiftyMarketData before and after 82,228 candles, 12 predictions, zero paper rows, six migration records. No new EF entities, storage or migrations. No migration applied. SHA-256 of all five serving models matched [Phase 1](BEL_V2_Architecture_Audit.md) before and after. No provider calls, orders, dataset writes, ML changes or authenticated live validation.

## Files

New backend/NiftyPrediction.Domain/OrderFlow.cs, backend/NiftyPrediction.Application/{OrderFlow,OrderFlowStatistics,BelOrderFlowService}.cs, backend/NiftyPrediction.Tests/BelOrderFlowTests.cs, nifty/Controllers/BelOrderFlowController.cs and nifty/Hubs/BelOrderFlowPublisher.cs. Modified backend/NiftyPrediction.Infrastructure/BelMarketDepthService.cs, backend/NiftyPrediction.Tests/BelDepthTests.cs (shared partial fixture), nifty/Program.cs and nifty/appsettings.Development.json. Four Phase04 documents plus tracker and roadmap.
