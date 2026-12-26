# BEL Advanced Prediction V2 · Phase 1 architecture audit

**2026-12-26 IST · Phase 1 complete · Phase 2 not started.** Documentation and SELECT-only inspection. No source edits, model training, inference, database writes, migration commands, authenticated broker access, live collection or orders. No profitability claim.

[Permanent tracker](BEL_V2_Implementation_Progress.md) · [Roadmap](BEL_V2_Development_Roadmap.md) · [Provider evidence](BEL_V2_Provider_Capabilities.md)

## Decision

Keep V1 isolated and preserve NO_TRADE. The paper journal is implemented offline but its SQL table is absent. A compatibility problem precedes journal activation. SQL Server 2008 R2 rejects OFFSET/FETCH and the signals endpoint uses EF Skip/Take. A second issue is the absence of a demonstrated contemporaneous BEL five-minute risk producer. Do not equate successful migration with working live signals.

## Repository and service map

The market solution is D:\Project\nifty\nifty (NseMcpApi.slnx). The Python and Angular root is D:\Personal\Project_tut\NiftyLightGBM_App. Angular is actually under app/frontend, outside the first tree. Relative .NET paths below use backend/NiftyPrediction.* or nifty. Python paths use the second root.

| Area | Implemented evidence | Constraint or missing capability |
|---|---|---|
| Domain | Domain/MarketTick.cs, MarketCandle.cs, PredictionHistory.cs, BelPaperSignal.cs | Tick has price, time, event ID, optional sequence and volume delta. No book, contract lifecycle, bid/ask event or aggressor representation. |
| Application | Application/LiveCandleAggregation.cs, HistoricalBackfill.cs, SessionCoverage.cs, NseCalendar.cs | Finalized 1m and 5m bars, quality gates, session time, gap checks and configured holidays. Gap recovery status is unrelated to price recovery. No proof of special-session coverage. |
| BEL logic | Application/BelEarlyWarningService.cs, BelPressure.cs, BelMinuteModel.cs, BelPrediction.cs | Minute fall/rise rules, multi-index confirmation, five-minute pressure and two-bar traps. OrderBookAvailable defaults false. No depth-aware V2 or recovery state machine. |
| Persistence | Infrastructure/MarketDataDbContext.cs, EfMarketCandleRepository.cs, EfPredictionHistoryStore.cs | EF Core SQL Server, unique candle and prediction keys. No raw quote or feature store. Design-time MarketDataDesignTimeFactory.cs reads ConnectionStrings__MarketData and can fall back to LocalDB. Runtime uses MarketData configuration. |
| Authentication | Infrastructure/SmartApiOptionsConfiguration.cs, SmartApiAuthenticationService.cs, TotpCodeGenerator.cs, nifty/Program.cs | Typed configuration, TOTP, session and refresh paths exist. Credentials and runtime entitlement were not tested. Do not put secrets in reports. |
| Historical | SmartApiHistoricalCandleClient.cs, HistoricalRequestRateLimiter.cs, BelUniverse.cs, nifty/Controllers/BelCollectionController.cs | NSE master resolution, regular session filtering, validation, retry, 30/100-day ranges and duplicate protection. BEL loops instruments and counts gaps. The separate NIFTY status/resume flow does not prove a durable per-instrument BEL checkpoint. |
| Live | SmartApiLiveCollectorService.cs, SmartApiWebSocketConnection.cs, BelLiveCollector.cs | NIFTY mode 1 LTP and BEL universe mode 2 Quote. BEL uses cumulative volume differences, sequence checks and a bounded persistence queue. Queue saturation can drop bars and is logged. No mode 3 capture or raw replay. |
| API and scheduling | nifty/Program.cs, Controllers/BelPredictionController.cs, Infrastructure/AutomaticPredictionService.cs | Existing BEL intraday, pressure, history, early-warning and early-warning/ml routes. Hosted prediction scheduler calls NIFTY. No equivalent automatic five-minute BEL scoring call was identified on this path. |
| Python | src/inference_api.py, bel_api.py, bel_baseline.py, bel_early_api.py, bel_early.py | FastAPI adapters for NIFTY V1 (75 features), BEL five-minute direction/risk (14) and experimental minute A/B (24). No trained V2 release. |
| Paper journal | Application/BelPaperRules.cs, BelPaperMetrics.cs, Infrastructure/BelPaperJournal.cs, nifty/Controllers/BelPaperController.cs | Separate worker, JSON input snapshots, outcome marks, uniqueness and read endpoints. Pending table, in-memory event queue, aggregate reads across all history. Process loss before insert can lose events. |
| Angular and SignalR | app/frontend/src/app/market-dashboard.component.ts, market-feed.service.ts, bel-paper.component.ts, app.routes.ts, proxy.conf.json, nifty/Hubs/MarketHub.cs | Charts, modes, warnings and paper panel. BEL group on /hubs/market. Market and BEL journal routes proxy to 5193. General /api fallback goes to 5180, a separate app/backend/NiftyTrading.Api/Program.cs with its own simulated portfolio. Never send journal traffic to that portfolio. |

## 1 · Current architecture

```mermaid
flowchart LR
  Angel[SmartAPI historical and live] --> Infra[.NET collectors and EF repositories]
  Infra --> SQL[(NiftyMarketData)]
  SQL --> Rules[Application rules and as-of reads]
  Rules --> API[NseMcpApi]
  API <--> Py[FastAPI adapters and frozen LightGBM models]
  API --> History[Prediction recorder]
  History --> SQL
  Infra --> Hub[MarketHub]
  History --> Hub
  Hub --> UI[Angular market dashboard]
  UI --> API
  Infra -. optional minute warning .-> Worker[Paper worker]
  Worker --> Py
  Worker -. missing table .-> Journal[(BelPaperSignals pending)]
  Worker -. notifications .-> Hub
```

## 2 · Proposed V2 architecture

```mermaid
flowchart LR
  Source[Authorized snapshots and contract master] --> Adapter[Versioned decoder and clock checks]
  Adapter --> Buffer[Bounded queue with loss accounting]
  Buffer --> Store[(Immutable partitioned event archive)]
  Store --> Replay[Deterministic event-time replay]
  Buffer --> State[Live book state]
  Replay --> Features[Shared causal feature definitions]
  State --> Features
  Features --> FS[(Versioned features and provenance)]
  FS --> Research[Offline walk-forward experiments]
  Research --> Gate{Independent approval}
  Gate -->|paper only| Shadow[Isolated shadow scoring]
  Shadow --> Audit[(SQL summaries and journal)]
  Audit --> Read[Read-only API and SignalR]
  Gate -->|insufficient evidence| Abstain[NO_TRADE]
```

Proposed components are future work. No live trading or order path. Keep source timestamps, receipt timestamps and availability cutoffs separate. Use bounded hand-offs, observable backpressure and explicit discontinuity markers.

## 3 · Collection workflow

```mermaid
flowchart TD
  Master[NSE instrument resolution] --> REST[Historical chunks]
  Master --> WS[Live LTP or Quote]
  REST --> Parse[Parse UTC and check IST session and OHLC]
  WS --> Tick[Sequence and volume checks]
  Tick --> Final[Finalize one-minute and five-minute bars]
  Parse --> Key[Unique symbol interval and UTC start]
  Final --> Key
  Key --> DB[(MarketCandles)]
  DB --> Prefix{Continuous finalized BEL prefix?}
  Prefix -->|yes| Warning[Minute warning and context]
  Prefix -->|no| Gap[Unavailable and coverage review]
  Warning -->|live insert only and enabled| Paper[Paper queue]
  WS -. proposed mode 3 .-> Depth[Validated snapshots with reset markers]
```

The BEL warning service stops at the first invalid or ambiguous minute. Do not fill gaps. Historical backfill or reading the dashboard does not open paper positions.

## 4 · ML prediction workflow

```mermaid
flowchart TD
  Cutoff[Decision cutoff T] --> Bars[Only completed candles available by T]
  Bars --> Five[Five-minute BEL direction and fall risk]
  Five --> Risk[(PredictionHistory with generation time)]
  Bars --> W[One-minute rules and five-minute pressure]
  Risk -->|generated by T and matched to bucket| W
  W --> A[Minute A and B feature validation]
  A --> V1[Existing V1 probability and qualified threshold check]
  V1 --> Agree{Both targets and combined risk agree?}
  Agree -->|no or missing| N[Observe NO_TRADE]
  Agree -->|yes and eligible| P[Simulated short only]
  P --> Eval[Later completed bars at 3 5 and 10 minutes]
  N --> Eval
  Eval --> Metrics[Observed outcomes and coverage]
```

The adapter checks training cutoff, feature alignment and probability validity. Current A and B training ends on 2026-11-18 and both thresholds are null. An opening is therefore not expected. For a risk prediction created after the five-minute close, do not assign it retroactively to the minute ending at that close. A later eligible minute may use it only while it still matches the required bucket. The first minute warning and context may arrive in different persistence order. Log availability and abstention reasons.

## 5 · Angular integration workflow

```mermaid
sequenceDiagram
  participant D as Angular market dashboard
  participant A as NseMcpApi
  participant H as MarketHub
  participant J as Journal worker
  D->>A: Read candles and BEL warning history
  D->>H: SubscribeBel
  H-->>D: CandleFinalized and BelEarlyWarningUpdated
  H-->>D: BelPressureUpdated and PredictionCompleted
  D->>A: GET signals, performance, coverage outside replay
  A-->>D: Data or unavailable state
  opt Journal enabled and SQL committed
    J->>H: Created or evaluated event
    H-->>D: BelPaperSignalCreated or BelPaperSignalEvaluated
    D->>A: Refresh journal
  end
```

## Read-only SQL evidence

Checked DESKTOP-8IQS2SO\SQLEXPRESS123, NiftyMarketData, ONLINE, Express 64-bit 10.50.4000.0 SP2, compatibility level 100. The data file had 13 MiB allocated and 12.8125 MiB used. Log allocation was 5.5625 MiB. These are database file measurements, not free disk capacity.

| dbo table | Rows | Observation |
|---|---:|---|
| MarketCandles | 82,228 | Unique symbol, interval, start index confirmed |
| MarketCollectionStatuses | 2 | Readable |
| MarketLiveCollectorStatuses | 1 | Row count alone cannot establish a healthy current feed |
| PredictionHistory | 12 | Six BEL direction and six risk, all generated on Dec 26 for Dec 24 inputs |
| __EFMigrationsHistory | 5 | All report EF 8.0.22 |
| BelPaperSignals | absent | Sixth migration exists in source only |

Applied IDs in order are 20261224170400_InitialMarketSchema, 20261225003732_AddMarketCollectionStatuses, 20261225004253_AddCollectionStatusUpdatedAt, 20261225011613_AddLiveCollectorStatusAndCandleQuality and 20261226023114_AddPredictionHistory. Comparing checked-in migrations to SQL history gives exactly one pending ID, 20261226125046_AddBelPaperSignals. No update or EF command was run during Phase 1.

### Regular-session coverage

IST dates range from 2026-07-01 through 2026-12-24 except NIFTY 1m, which begins Dec 18. Counts use observed dates and the regular 09:15 inclusive to 15:30 exclusive grid. They are not an exchange holiday reconciliation. Special sessions and wholly absent dates require separate review.

| Symbol | Minutes | Stored | Regular | Observed dates | Full grids | Missing slots on observed dates |
|---|---:|---:|---:|---:|---:|---:|
| BEL | 1 | 44,310 | 44,310 | 122 | 36 | 1,440 |
| BEL | 5 | 8,967 | 8,967 | 122 | 37 | 183 |
| NIFTY | 1 | 1,875 | 1,875 | 5 | 5 | 0 |
| NIFTY | 5 | 8,994 | 8,990 | 122 | 37 | 160 |
| BANKNIFTY | 5 | 8,987 | 8,987 | 122 | 37 | 163 |
| PSE | 5 | 9,095 | 9,095 | 122 | 78 | 55 |

- All 82,228 rows are final. Read-only checks found zero duplicate key groups, non-UTC offsets, misaligned starts or inconsistent OHLC. Four NIFTY 5m rows at 15:35 IST on Dec 18, 21, 22 and 23 remain Unknown. All other 82,224 are HistoricalValidated. Row-level quality does not prove session completeness.
- BEL 1m has 125 bars starting 13:25 on July 1 and 85 dates with 361 bars from Aug 3 through Dec 4. The 15:15 through 15:24 slots each occur on only 37 dates overall. The latest ten observed BEL dates are complete. Only 36 dates have full joint grids for BEL 1m and 5m plus all three five-minute indexes. Do not infer the cause of missing minutes from timestamps alone.
- All index volumes in this snapshot are zero. BEL has 71 one-minute and 58 five-minute zero-volume bars. Preserve source values and investigate semantics. Never infer order flow from index zeros or substitute futures volume.
- All 12 BEL predictions are retrospective. None qualifies as real-time confirmation for its original input session. Five-minute risk reads enforce generation time. No journal event history exists on this target.

### Compatibility and storage risks

A SELECT-only pagination probe returned SQL errors 102 and 153 for OFFSET/FETCH. BelPaperController.Signals calls Skip/Take, typically translated into that syntax. The endpoint itself was not executed. EF InMemory cannot test the SQL dialect. Microsoft documents [OFFSET/FETCH from SQL Server 2012](https://learn.microsoft.com/en-us/sql/t-sql/queries/select-order-by-clause-transact-sql?view=sql-server-ver16) and the [2008 R2 support lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/microsoft-sql-server-2008-r2). Prove generated queries and migration compatibility on an isolated copy or move to a supported server before authorizing the change. Changing a compatibility number cannot add syntax missing from the engine.

For capacity planning assume 22,500 seconds per regular session, one instrument and 379 bytes per [Snap Quote frame](https://smartapi.angelone.in/docs). These are scenarios, not measured event rates.

| Frames/s | Frames/day | Raw MB/day | Raw GB/250 sessions |
|---:|---:|---:|---:|
| 1 | 22,500 | 8.53 | 2.13 |
| 5 | 112,500 | 42.64 | 10.66 |
| 10 | 225,000 | 85.28 | 21.32 |

Multiply by subscribed instruments and actual open seconds. Metadata, relational overhead, indexes, logs, backups and replicas add cost. Compression needs measurement. The [10 GB Express planning limit](https://learn.microsoft.com/en-us/answers/questions/1696121/data-of-15gb-from-sql-2000-to-sql-2012-via-sql-200) makes raw depth retention in this database unsuitable. Prefer licensed, encrypted, date/instrument-partitioned archival storage with checksums and retention rules. Keep manifests, quality summaries, decisions and evaluations in SQL. Measure actual throughput and disk headroom before committing capacity.

## Model and test baseline

SHA-256 recomputed read-only from the Python root. All five match the [paper phase record](BEL_Paper_Trading_Evaluation.md).

| Artifact under models | SHA-256 |
|---|---|
| nifty_lightgbm.joblib | 93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170 |
| bel/direction.txt | a2ce01c54dc20c20559c825c31f36c0f4d77c211fb26b7fb706e9fde29e3ab4b |
| bel/risk.txt | 50893a9f08ac62f1aa7d3ca6815d34a66854676564209d8a046687a40c433461 |
| bel_early_1m_v1/A.txt | c7b3c449731a6de98495a45a9a7a22f2279fc3b4b5d78235dfa41be13de8cc88 |
| bel_early_1m_v1/B.txt | d7c8c78b45387b853839dfb0e3672bdbb5f5c33ffd90f46b9a0ca9bb1fa58fff |

All 45 WF01 experimental boosters also matched models/bel_early_1m_experiments/WF01/results/index.csv. Its SHA-256 is fd26eaff4246da5a435cb565612adc428bc850084930085bbd23d0c7c6e0bf52. The prior Python docs/BEL_Early_1M_Experiment_Evaluation.md records no qualified deployment. Preserve all models.

The previous recorded Release build had zero warnings/errors, .NET 118 passed, Python 429 passed plus 163 subtests and Angular 32 passed across eight files with a successful production build. These are inherited offline results, not a new test execution. Phase 1 used static inspection, hashing and SELECTs only. No authenticated entitlement, end-to-end SQL journal or live latency claim.
