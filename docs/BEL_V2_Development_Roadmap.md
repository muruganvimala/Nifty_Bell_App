# BEL V2 development roadmap

2026-12-28 · Phases 1, 2A and 2B completed. Phases 3–5 and 5A plus Phases 6, 6A, 7, 8, 9, 10, 11, 12, 13 and 14 OFFLINE_VERIFIED / LIVE_VALIDATION_PENDING. Phase 15 OFFLINE_VERIFIED. [Architecture and evidence](BEL_V2_Architecture_Audit.md) · [Provider review](BEL_V2_Provider_Capabilities.md) · [Authoritative progress tracker](BEL_V2_Implementation_Progress.md)

## Phase 2 outcome and retained migration checklist

**Phase 15 is offline verified. Live observation remains separately gated.** See the [integration assessment](BEL_V2_Phase15_FinalIntegration.md). [Phase 13 qualification](BEL_V2_Phase13_Qualification.md) retains NO_TRADE. [Phase 12 comparison](BEL_V2_Phase12_ModelComparison.md) retains [NO_TRADE](BEL_V2_Phase12_Recommendation.md). [Phase 11 offline features](BEL_V2_Phase11_Features.md) need [gap recovery](BEL_V2_Phase11_GapRecovery.md) and prospective validation. [Phase 10 breakout and trap research](BEL_V2_Phase10_BreakoutTraps.md) requires [live validation](BEL_V2_Phase10_LiveValidation.md). [Phase 9 recovery](BEL_V2_Phase09_Recovery.md) needs [prospective verification](BEL_V2_Phase09_LiveValidation.md). [Phase 8 implementation](BEL_V2_Phase08_SuddenMovement.md) needs [unseen observations](BEL_V2_Phase08_LiveValidation.md). [Phase 7 research](BEL_V2_Phase07_MarketRegime.md) requires [fresh prospective observations](BEL_V2_Phase07_LiveValidation.md). [Derivatives offline results](BEL_V2_Phase06_Derivatives.md) require [authorized live validation](BEL_V2_Phase06_LiveValidation.md). [Physical archival and replay](BEL_V2_Phase05A_ParquetArchive.md) verified offline. [Liquidity](BEL_V2_Phase05_Liquidity.md) requires [live validation](BEL_V2_Phase05_LiveValidation.md). [OFI](BEL_V2_Phase04_OrderFlow.md) awaits [live validation](BEL_V2_Phase04_LiveValidation.md). [Phase 3 offline results](BEL_V2_Phase03_OrderBook.md) require [live validation](BEL_V2_Phase03_LiveValidation.md) before using real depth. [Phase 2A](BEL_V2_Phase02A_SQL_Compatibility.md) fixed paging. [Phase 2B](BEL_V2_Phase02B_Migration_Report.md) verified backup recovery, physical SQL behavior and HTTP responses, applied only AddBelPaperSignals and enabled the Development journal. Do not reapply the migration. The checklist below records the original gates for reference.

1. In a separately approved maintenance phase, confirm runtime and design-time target identity independently. Verify the five previous migration IDs, the one pending journal migration, baseline counts, protected model hashes and a recoverable backup. Stop on drift or a LocalDB target.
2. Recheck [the existing forward script](AddBelPaperSignals.sql). Do not generate a duplicate. The TOP and ROW_NUMBER fix preserves skip/take. Test actual journal reads, writes and revision handling separately. See [supported server options](BEL_V2_SQL_Server_Upgrade_Recommendation.md).
3. First exercise the change on an isolated representative copy, including SQL Server value conversion, timestamps, concurrency revision, unique-key collision, initial and later pages, empty responses, all four GET routes, restart settlement and abstentions. A fake hub or EF InMemory test is insufficient for this gate.
4. Only after explicit database approval, apply the one reviewed migration to the verified target. Compare all pre-existing tables and migration records, verify both journal indexes, key and zero pending migrations. Rehearse recovery from the approved backup. No speculative rollback that drops journal records.
5. Keep collectors and journal worker off during schema checks. Separate any later authorized live-feed testing. Verify that no unqualified model opens a simulation. Journal readiness and trading performance are different questions.

## Deferred issues recorded during Phase 2A

| Work item | Evidence and next investigation | Future owner |
|---|---|---|
| Historical BEL gap recovery | Reconcile 1,440 missing one-minute slots on observed dates with session calendar and source availability. No synthetic bars. | [Before training](BEL_V2_Phase11_GapRecovery.md) |
| Joint market context | Only 36 complete common sessions across BEL 1m and 5m plus the three 5m indexes. Recount after recovery and qualify training slices. | Phases 7 and 11 |
| BEL automatic five-minute scheduler | Produce contemporaneous risk scores with explicit generation timestamps and duplicate protection. No retrospective confirmation. | Phases 8 and 15 |
| Five-level WebSocket depth | Verify mode 3 rights, side and scale, loss detection and replay. | Phase 3 |
| Separate Parquet storage | Phase 5A implemented. Confirm rights and real storage budget before sustained capture. | Phases 3, 5A and 11 |
| SQL Server TLS compatibility | Review x64 SP2 servicing, client protocols, certificate validation and secure transport against the proposed supported target. | Infrastructure review before network rollout |

## Capability and acceptance plan

“Partial” below describes reusable V1 work. It does not imply that work on a future V2 phase has started.

| Phase | Existing functionality | Missing work and exit evidence |
|---:|---|---|
| 1 | **Implemented** · Clean Architecture, FastAPI, Angular, SQL and provider evidence inspected | Four linked documents, five diagrams, hashes, migration and coverage baseline. No runtime changes. |
| 2A | **Completed** · SQL 2008-compatible paging and read-only validation | See the compatibility report. |
| 2B | **Completed** · Journal migration and Development configuration | [128 tests and SQL integration evidence](BEL_V2_Phase02B_SQL_Integration.md). Main journal empty. Keep live collection off pending separate authorization. |
| 3 | **OFFLINE_VERIFIED** · [Snap Quote mapping](BEL_V2_Phase03_BinaryPacketMapping.md), bounded ingestion, OBI, API, hub and [storage design](BEL_V2_Phase03_StorageDesign.md) | LIVE_VALIDATION_PENDING. Verify actual access, mapping, recovery and volume parity. No raw recording or live socket enabled. |
| 4 | **OFFLINE_VERIFIED** · [Snapshot OFI](BEL_V2_Phase04_Formulas.md), matched prices, acceleration, rolling statistics, REST and hub | LIVE_VALIDATION_PENDING. [Verify continuity, reference calculations, capacity and volume parity](BEL_V2_Phase04_LiveValidation.md). No signed trade attribution. |
| 5 | **OFFLINE_VERIFIED** · [Quote liquidity](BEL_V2_Phase05_Formulas.md), [events](BEL_V2_Phase05_EventLifecycle.md), REST and hub | LIVE_VALIDATION_PENDING. Validate actual timing, retention, false positives and cutoffs. No aggressor attribution. |
| 5A | **OFFLINE_VERIFIED** · [Parquet archive](BEL_V2_Phase05A_ParquetArchive.md), [replay](BEL_V2_Phase05A_ReplayGuide.md) and exact retention increase | LIVE_VALIDATION_PENDING. Verify real feed rights, coverage, disk reserve and recovery before capture. |
| 6 | **OFFLINE_VERIFIED** [Research pipeline](BEL_V2_Phase06_Derivatives.md) | Verify NFO rights, timestamp semantics, contract coverage, partial PCR, rollover, volume and archive growth on approved data. No live entitlement established. |
| 6A | **OFFLINE_VERIFIED** [Session automation](BEL_V2_Phase06A_LiveObservation.md) | Complete [operator checklist](BEL_V2_Phase06A_LiveValidationChecklist.md) with authorization. Review archive memory, entitlements, real timestamp quality and daily research evidence. |
| 7 | **OFFLINE_VERIFIED** Independent trend, volatility and structure with causal transitions and three statistical comparisons | [Walk-forward evaluation](BEL_V2_Phase07_HistoricalEvaluation.md) does not qualify the filter. Collect fresh synchronized observations before live use. |
| 8 | **OFFLINE_VERIFIED** Independent directional research, distinct events, frozen comparisons and lifecycle integration | [Results](BEL_V2_Phase08_HistoricalEvaluation.md) do not qualify for deployment. Verify live latency, coverage and prospective lead. |
| 9 | **OFFLINE_VERIFIED** Causal decline, stabilization, recovery and failure tracking | [Matched study](BEL_V2_Phase09_HistoricalEvaluation.md) does not qualify alerts for deployment. Require fresh synchronized observations. |
| 10 | **OFFLINE_VERIFIED** Frozen levels, separate risks and confirmations, purged replay | [Matched study](BEL_V2_Phase10_HistoricalEvaluation.md) found high false-alert rates. Collect prospective market evidence. |
| 11 | **OFFLINE_VERIFIED** - [R01 quality](BEL_V2_Phase11_Quality.md) and [causal checks](BEL_V2_Phase11_Leakage.md) | [Readiness](BEL_V2_Phase11_Readiness.md) requires gap repair, real D/E inputs, live timestamps and unseen dates. |
| 12 | **OFFLINE_VERIFIED** - [R01 experimental models](BEL_V2_Phase12_Training.md) | Fresh data and timing evidence required. No activation or threshold qualification. |
| 13 | **OFFLINE_VERIFIED** - [calibration](BEL_V2_Phase13_Calibration.md), [selective precision](BEL_V2_Phase13_Thresholds.md) | No qualified model. Prospective sessions, archive timing and reliability checks required. |
| 14 | **OFFLINE_VERIFIED** [Angular intelligence](BEL_V2_Phase14_Dashboard.md) | Historical SQL and replay checked in Chrome. Live timing, subscriptions and reconnect still require authorization. RESEARCH_ONLY and NO_TRADE remain in force. |
| 15 | **OFFLINE_VERIFIED** · [Final integration](BEL_V2_Phase15_FinalIntegration.md) | [Dated automation](BEL_V2_LiveObservation_Runbook.md) and [frozen review](BEL_V2_ProspectiveValidation.md) implemented. LIVE_VALIDATION_PENDING, DATA_COLLECTION_REQUIRED and MODEL_QUALIFICATION_PENDING. At least 30 approved unseen days. NO_TRADE. |

## Research controls and stop conditions

Open after Phase 6A: [live gates and retention review](BEL_V2_Phase06A_LiveValidationChecklist.md) for depth, OFI, liquidity, NFO and storage. [SEC-05](BEL_V2_Phase06A_HealthMonitoring.md#sec-05) remediated in the test dependency graph on 2026-12-27.

- Keep original models, schemas and raw datasets immutable. Existing SQL history has no book evidence. Never generate synthetic depth to claim historical predictive power.
- Check the [provider matrix](BEL_V2_Provider_Capabilities.md) before specifying features. If depth or derivative rights are unavailable, defer dependent phases or approve a separately labeled reduced feature set. Never treat missing data as neutral flow.
- Preserve event, receipt, inference and publication times. Features must be available by the decision cutoff. Only outcome labels can look forward. A model trained through a date cannot produce unbiased validation on that same training period.
- The old 25-session holdout has already been inspected. Reserve newer dates before any threshold comparison. Report event-level precision/recall and distinct false alarms per session alongside window metrics, class prevalence, coverage, time/regime slices and uncertainty.
- A journal can collect research evidence with zero positions. Suspended feeds, stale books, unverified instrument mapping, unqualified thresholds or model disagreement must produce an explicit unavailable state or NO_TRADE.
- Phase 15 permits separately approved observation and paper validation only. Unattended operation remains an open acceptance item; no phase enables automatic trading.
