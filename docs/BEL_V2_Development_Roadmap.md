# BEL V2 development roadmap

2026-12-27 · Phases 1, 2A and 2B completed. Phase 3 OFFLINE_VERIFIED / LIVE_VALIDATION_PENDING. [Architecture and evidence](BEL_V2_Architecture_Audit.md) · [Provider review](BEL_V2_Provider_Capabilities.md) · [Authoritative progress tracker](BEL_V2_Implementation_Progress.md)

## Phase 2 outcome and retained migration checklist

**Stop before Phase 4.** [Phase 3 offline results](BEL_V2_Phase03_OrderBook.md) require [live validation](BEL_V2_Phase03_LiveValidation.md) before using real depth. [Phase 2A](BEL_V2_Phase02A_SQL_Compatibility.md) fixed paging. [Phase 2B](BEL_V2_Phase02B_Migration_Report.md) verified backup recovery, physical SQL behavior and HTTP responses, applied only AddBelPaperSignals and enabled the Development journal. Do not reapply the migration. The checklist below records the original gates for reference.

1. In a separately approved maintenance phase, confirm runtime and design-time target identity independently. Verify the five previous migration IDs, the one pending journal migration, baseline counts, protected model hashes and a recoverable backup. Stop on drift or a LocalDB target.
2. Recheck [the existing forward script](AddBelPaperSignals.sql). Do not generate a duplicate. The TOP and ROW_NUMBER fix preserves skip/take. Test actual journal reads, writes and revision handling separately. See [supported server options](BEL_V2_SQL_Server_Upgrade_Recommendation.md).
3. First exercise the change on an isolated representative copy, including SQL Server value conversion, timestamps, concurrency revision, unique-key collision, initial and later pages, empty responses, all four GET routes, restart settlement and abstentions. A fake hub or EF InMemory test is insufficient for this gate.
4. Only after explicit database approval, apply the one reviewed migration to the verified target. Compare all pre-existing tables and migration records, verify both journal indexes, key and zero pending migrations. Rehearse recovery from the approved backup. No speculative rollback that drops journal records.
5. Keep collectors and journal worker off during schema checks. Separate any later authorized live-feed testing. Verify that no unqualified model opens a simulation. Journal readiness and trading performance are different questions.

## Deferred issues recorded during Phase 2A

| Work item | Evidence and next investigation | Future owner |
|---|---|---|
| Historical BEL gap recovery | Reconcile 1,440 missing one-minute slots on observed dates with session calendar and source availability. No synthetic bars. | Historical data quality before Phase 11 |
| Joint market context | Only 36 complete common sessions across BEL 1m and 5m plus the three 5m indexes. Recount after recovery and qualify training slices. | Phases 7 and 11 |
| BEL automatic five-minute scheduler | Produce contemporaneous risk scores with explicit generation timestamps and duplicate protection. No retrospective confirmation. | Phases 8 and 15 |
| Five-level WebSocket depth | Verify mode 3 rights, side and scale, loss detection and replay. | Phase 3 |
| Separate Parquet storage | Confirm retention rights, partitioning, checksums, compression and data budget before sustained raw capture. | Phases 3 and 11 |
| SQL Server TLS compatibility | Review x64 SP2 servicing, client protocols, certificate validation and secure transport against the proposed supported target. | Infrastructure review before network rollout |

## Capability and acceptance plan

“Partial” below describes reusable V1 work. It does not imply that work on a future V2 phase has started.

| Phase | Existing functionality | Missing work and exit evidence |
|---:|---|---|
| 1 | **Implemented** · Clean Architecture, FastAPI, Angular, SQL and provider evidence inspected | Four linked documents, five diagrams, hashes, migration and coverage baseline. No runtime changes. |
| 2A | **Completed** · SQL 2008-compatible paging and read-only validation | See the compatibility report. |
| 2B | **Completed** · Journal migration and Development configuration | [128 tests and SQL integration evidence](BEL_V2_Phase02B_SQL_Integration.md). Main journal empty. Keep live collection off pending separate authorization. |
| 3 | **OFFLINE_VERIFIED** · [Snap Quote mapping](BEL_V2_Phase03_BinaryPacketMapping.md), bounded ingestion, OBI, API, hub and [storage design](BEL_V2_Phase03_StorageDesign.md) | LIVE_VALIDATION_PENDING. Verify actual access, mapping, recovery and volume parity. No raw recording or live socket enabled. |
| 4 | **Missing** · BEL cumulative volume delta is unsigned | Compute signed changes in displayed queues with explicit price-level transitions, separate from estimated trade direction. Require coherent snapshot sequences. Reset after gaps. Test equal size, price moves and stale feeds. |
| 5 | **Missing** · Candle pressure is a proxy | Define liquidity removal, refill and absorption hypotheses using predeclared trailing windows, price response and persistence. Reject stale data. Test cancellations versus trades as ambiguous cases. No claims about participant identity or intent. |
| 6 | **Missing** · Current master filter is NSE cash and indexes only | Verify BEL NFO eligibility and entitlements. Archive dated contract maps, expiry, strike, option side, lot and price scale. Validate basis, OI deltas and strike coverage across rolls. Keep unavailable derivatives separate. |
| 7 | **Partial** · Three-index majority and time buckets in paper reports | Build causal trend, volatility and liquidity states with a defined unknown state. Fit cutoffs on prior sessions only. Verify session transitions, stale index inputs and state stability. |
| 8 | **Partial** · Fall and rise rule scores, directional five-minute and downside models | Specify separate rise and fall labels, horizon, alert lead time and abstention logic before fitting. Benchmark against frozen V1. Never route minute features to five-minute models. |
| 9 | **Missing** · Data-gap recovery exists, price recovery does not | Define drawdown, stabilization, base, reclaim, invalidation and timeout transitions. Confirm only with closed observations available by decision time. Test second declines and interrupted sessions. |
| 10 | **Partial** · Five-minute breakout, breakdown, bull and bear trap rules | Add separately labeled depth and flow confirmation. Preserve the original breakout time and later confirmation time. No backdated predictions. Evaluate against candle-only traps. |
| 11 | **Partial** · V1 feature extractors, offline files and SQL candle history | Version feature names, ordering, units, null policy, availability and lineage. Require point-in-time joins, archive manifests, training-serving parity, truncation tests and a storage budget. Define raw capture fields before Phase 3. |
| 12 | **Partial** · Isolated WF01 experiments and expanding folds | Freeze benchmarks. Evaluate V2 ablations per feature family and regime on chronological sessions. Keep entire future label windows inside each split. Exclude missing horizons and purge overlap across boundaries. Hash each new artifact. |
| 13 | **Partial** · Prior sigmoid evaluation and abstention checks | Pre-register minimum support, precision, recall, false alarms/session and calibration criteria. Fit calibration on earlier out-of-fold predictions only. Check Brier, log loss, reliability, PR-AUC, uncertainty and session stability. Use a fresh untouched evaluation set. Keep NO_TRADE on failure. |
| 14 | **Partial** · Market dashboard, existing APIs, SignalR, paper panel | Add versioned read-only V2 views for provenance, staleness, probabilities, unavailable inputs and audit reasons. Keep paper and live states distinct. Test reconnect, event ordering, duplicates, failed requests and replay isolation. |
| 15 | **Partial** · Hosted collectors, heartbeat and NIFTY scheduling | Add supervised startup with safe flags, readiness checks and clock synchronization. Verify contemporaneous BEL risk scheduling, queue lag, recovery, persistence and notification latency. Require separate authorization for live market data. No orders. |

## Research controls and stop conditions

- Keep original models, schemas and raw datasets immutable. Existing SQL history has no book evidence. Never generate synthetic depth to claim historical predictive power.
- Check the [provider matrix](BEL_V2_Provider_Capabilities.md) before specifying features. If depth or derivative rights are unavailable, defer dependent phases or approve a separately labeled reduced feature set. Never treat missing data as neutral flow.
- Preserve event, receipt, inference and publication times. Features must be available by the decision cutoff. Only outcome labels can look forward. A model trained through a date cannot produce unbiased validation on that same training period.
- The old 25-session holdout has already been inspected. Reserve newer dates before any threshold comparison. Report event-level precision/recall and distinct false alarms per session alongside window metrics, class prevalence, coverage, time/regime slices and uncertainty.
- A journal can collect research evidence with zero positions. Suspended feeds, stale books, unverified instrument mapping, unqualified thresholds or model disagreement must produce an explicit unavailable state or NO_TRADE.
- Phase 15 is supervised observation and paper validation only. No phase in this roadmap enables automatic trading.
