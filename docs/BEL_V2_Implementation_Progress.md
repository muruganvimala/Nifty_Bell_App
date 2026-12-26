# BEL Advanced Prediction V2 · Permanent progress tracker

**2026-12-27 IST. Phases 1, 2A and 2B completed. Phase 3 OFFLINE_VERIFIED. Live validation pending. Phase 4 has not started.** Journal migration applied. No production journal fixtures, model decision changes, live validation or broker orders.

[Audit and diagrams](BEL_V2_Architecture_Audit.md) · [Roadmap and exit criteria](BEL_V2_Development_Roadmap.md) · [Provider capabilities](BEL_V2_Provider_Capabilities.md)

| Phase number | Phase name | Status | Dependencies | Files changed | Tests passed | Database migration status | Live verification status | Remaining work | Last updated date |
|---:|---|---|---|---|---|---|---|---|---|
| 1 | Architecture audit | COMPLETED | None | Four BEL_V2_*.md documents | Audit checks and 50 hashes matched. Prior test baseline below | 5 applied, 1 pending | Not required for audit | Refresh evidence upon material changes | 2026-12-26 |
| 2A | SQL compatibility and migration review | COMPLETED | 1 | BelPaperJournal.cs, BelPaperController.cs, BelPaperMetrics.cs, BelSqlCompatibilityTests.cs, [reports and tracker](BEL_V2_Phase02A_SQL_Compatibility.md) | 127/127 .NET including 4 SQL cases, snapshot and parser checks passed | Forward syntax parsed only, 5 applied and 1 pending | Read-only SQL and HTTP 503 verified, no live collection | Physical journal verification belongs to 2B | 2026-12-26 |
| 2B | Paper journal SQL rehearsal and migration | COMPLETED | 2A, explicit approval | BelPaperJournal.cs, BelPaperController.cs, BelPaperRehearsalTests.cs, appsettings.Development.json, [reports](BEL_V2_Phase02B_Migration_Report.md) | 128/128 .NET, 15 HTTP cases per database | 20261226125046_AddBelPaperSignals applied, 6 total, 0 pending | SQL and HTTP verified, no live feed | Retain rehearsal and backup. Live supervision deferred | 2026-12-26 |
| 3 | Market depth and order-book imbalance | OFFLINE_VERIFIED | 2B, authorized mode 3 for live validation | [Depth code, API, tests and documents](BEL_V2_Phase03_OrderBook.md) | 166/166 .NET, 5 depth GETs and Swagger passed | No migration, EF snapshot matches | LIVE_VALIDATION_PENDING | Verify entitlements, real packet mapping, timing, drops, recovery and volume parity | 2026-12-27 |
| 4 | Order-flow imbalance | PENDING | 3 | — | — | No flow store | Unverified | Build causal queue-change proxies and gap resets | 2026-12-26 |
| 5 | Liquidity disappearance and absorption | PENDING | 3, 4 | — | — | No event store | Unverified | Define and validate observable labels and ambiguity rules | 2026-12-26 |
| 6 | BEL futures and options | PENDING | 2, 3, NFO access | — | — | No NFO archive | Entitlement unknown | Verify dated contracts, OI, chain completeness and rolls | 2026-12-26 |
| 7 | Market regime classification | PENDING | 3, 4, optional 6 | — | — | No V2 state | V1 grouping only | Validate causal states and unknown fallback | 2026-12-26 |
| 8 | Sudden fall and rise V2 | PENDING | 4, 5, 7 | — | — | No V2 decisions | Unverified | Freeze independent labels, horizons and lead-time metrics | 2026-12-26 |
| 9 | Recovery and base formation | PENDING | 7, 8 | — | — | No recovery state | Unverified | Specify base, reclaim and failure transitions | 2026-12-26 |
| 10 | Fake breakout and trap detection | PENDING | 3, 4, 5, 7 | — | Prior candle tests only | No V2 evidence store | Unverified | Evaluate confirmed traps without backdating | 2026-12-26 |
| 11 | Feature engineering and storage | PENDING | 3–10, retention approval | — | V1 parity only | Storage design open | Unverified | Version schemas, causal joins and immutable partitions | 2026-12-26 |
| 12 | Advanced ML model experiments | PENDING | 8–11, new sessions | — | Prior WF01 research only | No changes planned yet | Unverified | Frozen comparisons, ablations and unseen evaluation | 2026-12-26 |
| 13 | Probability calibration and signal selection | PENDING | 12 | — | Prior WF01 rejected | Decision audit design open | NO_TRADE | Calibrate on past folds, require reliable unseen results | 2026-12-26 |
| 14 | Angular dashboard, API and SignalR | PENDING | 2, 11, 13 | — | Prior V1 tests only | Depends on read schema | Unverified | Add separate V2 read contracts and replay-safe UI | 2026-12-26 |
| 15 | Startup automation and live validation | PENDING | 2–14, explicit validation approval | — | — | Verify approved schema | Not started | Health checks, shutdown, recovery and paper-only supervision | 2026-12-26 |

## Baseline and evidence standards

- Phase 2A ran the .NET Release suite with 127 passing tests and zero skipped. [Details and rerun commands](BEL_V2_Phase02A_SQL_Compatibility.md). Earlier Python 429 tests plus 163 subtests and Angular 32 tests and build remain [historical evidence](BEL_Paper_Trading_Evaluation.md).
- [Phase 1 evidence](BEL_V2_Architecture_Audit.md) records the initial schema, coverage, model hashes and original pagination failure. Phase 2A replaced the unsupported query. [Phase 2B SQL and HTTP evidence](BEL_V2_Phase02B_SQL_Integration.md) verifies the physical journal. Live collection remains unverified.
- A dash means no V2 change or test result for that phase. Existing V1 functionality is listed separately in the roadmap. The pending migration and all existing code predate this tracker.
- Status vocabulary is PENDING (no work started), IN_PROGRESS (active work), IMPLEMENTED (changes exist), OFFLINE_VERIFIED (offline checks passed), LIVE_VALIDATION_PENDING (awaiting authorized observation), BLOCKED (prerequisite unresolved) and COMPLETED (phase acceptance met).
- At each phase boundary update the row with actual paths, ISO date, commands and outcomes or linked evidence, exact migration ID and database target verification, live session dates or explicit absence, blockers and next work. Append an entry below. Preserve older evidence and redact sensitive data. Never infer deployment from a generated migration or paper success from mocked tests.

## Change log

| Date IST | Phase | Change | Evidence or decision |
|---|---:|---|---|
| 2026-12-26 | 1 | Created four audit documents and the 15-phase baseline | SQL Express 2008 R2 pagination conflict. Journal migration remains pending. Stop before Phase 2. |
| 2026-12-26 | 2A | Replaced OFFSET/FETCH, streamed summaries, added SQL tests and [upgrade guidance](BEL_V2_SQL_Server_Upgrade_Recommendation.md) | Read-only projections passed. All four physical-table routes returned sanitized 503. Stop before 2B. |
| 2026-12-26 | 2B | [Backup and restore](BEL_V2_Phase02B_Backup_Recovery.md), rehearsal, authorized journal migration, Development worker enabled | Original table digests unchanged. Main journal empty. Phase 3 pending. |
| 2026-12-27 | 3 | Disabled depth ingestion, OBI, rolling statistics, API and throttled hub infrastructure verified offline | [Live checklist](BEL_V2_Phase03_LiveValidation.md). Synthetic packets only. Phase 4 pending. |
