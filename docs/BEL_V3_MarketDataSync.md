# BEL V3 market data sync

Implemented 2026-12-31. RESEARCH_ONLY / NO_TRADE. No new database migration.

## Workflow

Open **Sync Missing Data** on BEL Intelligence or Market Data. Choose Today, last 7/30 calendar days, custom dates, or since the last successful sync. Select BEL 1m/5m and NIFTY/BANKNIFTY/NIFTY PSE 5m. Preview reads SQL and the effective-dated NSE calendar; it makes no broker request. Only completed continuous-session slots are actionable. Invalid volume, quality, completion and OHLC are distinguished from absent candles. Auction rows are retained. Unverified dates block execution.

Both consent boxes are required to start or resume: historical access/SQL repair authorization and registered static-IP/entitlement confirmation. Preview expires after 15 minutes. Network preflight compares the configured header with observed outbound IPv4 before broker login. This does **not** independently verify the broker's registered account IP or entitlement. HTTP 403 stops on the first rejection; 429/transport/5xx use existing bounded retries and shared 2/sec, 40/min, 2000/hour limits. A different account entitlement or network configuration requires operator correction, not repeated automatic retries.

The background job persists state, progress, consent records, per-job Phase 2C checkpoints and hash-checked complete response caches. Closing the modal does not cancel a job. Cancel interrupts cooperatively and retains committed batches. After an API restart, active jobs become Interrupted; an explicit authorized Resume uses the original frozen scope, cutoff and checkpoint namespace. Complete cached responses can be reused; partial responses are never cached as complete. Previously completed legacy collection checkpoints cannot hide invalid records in a new sync. The existing collection-wide semaphore serializes UI and legacy collection within the API; a file lease prevents simultaneous sync workers across API processes.

The since-success preset uses the earliest last successful sync date across selected pairs, including that date so partial sessions cannot be skipped. Pairs without successful **sync history** fall back to configured EarliestDate (2024-01-01). Legacy checkpoints are not inferred to be successful sync history. The preview always exposes the resulting actual scope before authorization.

## Persistence and provenance

Normal repository behavior is unchanged. The authorized sync scope uses `HistoricalRepairRepository`: a serializable SQL transaction preserves every valid existing row, inserts missing rows and repairs invalid projections only with validated, finalized provider candles. The unique candle index remains the final duplicate barrier. No volume or prices are interpolated.

Each batch writes original/replacement snapshots and actual recovery availability time to a durable prepared provenance file before SQL mutation, then records a commit marker. Raw provider responses use the existing historical archive. Original raw live/auction/prospective archives are untouched. A prepared file without a commit marker is an ambiguous interruption and blocks resume pending SQL review; filesystem and SQL cannot provide a single atomic distributed transaction. Back up the job/provenance directories together with SQL. Job disk permissions must allow the API account to write.

After full or partial recovery, affected dates pass through existing movement/regime/recovery/trap/107-feature services and the frozen five-plan V3 and ten-target minute replay services. Eligible outputs and exact unavailability reasons go to versioned `retrospective-predictions-*.jsonl`, with original input clocks and actual recomputation time. These files are **RETROSPECTIVE**, never original prospective journal entries. Cohort, missing-feature and model protections remain enabled. SQL recovery can complete while research targets remain unavailable. The dialog reports scored/unavailable target counts; existing dashboard analysis endpoints refresh without changing date, interval, horizon or mode. A missing historical context, incomplete session or unavailable Python service is not repaired by fabricating features.

## API and configuration

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/market/sync/preview` | Read-only SQL/calendar coverage preview |
| POST | `/api/market/sync/jobs` | `{previewId,authorized:true,registeredIpConfirmed:true}`; enqueue |
| GET | `/api/market/sync/jobs` | Durable history and current progress |
| POST | `/api/market/sync/jobs/{id}/cancel` | Cooperative cancel |
| POST | `/api/market/sync/jobs/{id}/resume` | Explicit authorization of original scope |
| GET | `/api/market/sync/status` | Active job and startup coverage |

Mutations and preview are loopback-only; foreign browser Origins are rejected. This is a local desktop application control, not a substitute for identity-based access control if the API is deployed to multiple users. Successful enqueue/cancel returns 202; invalid scope/consent returns 400; conflicting execution returns 409; remote/foreign-origin calls return 403. Provider failures are persisted as job states with sanitized diagnostics.

Existing `MarketData:AngelOne` User Secrets, SQL connection and Python research configuration are reused. New optional `MarketData:Sync` keys:

```json
{
  "DetectOnStartup": true,
  "StartupRecoveryAuthorized": false,
  "RegisteredIpConfirmed": false,
  "StartupAuthorizationUntilUtc": null,
  "EarliestDate": "2024-01-01"
}
```

`Path` optionally relocates the job store; default `%LOCALAPPDATA%\NiftyPrediction\market-sync`. Under it are preview/job JSON, authorization files, per-job checkpoints/responses/repairs, startup coverage and retrospective research outputs. Startup detection reads SQL only. Automatic recovery requires both authorization flags and an unexpired UTC deadline; no startup recovery authorization was enabled during this implementation. No recurring task was added.

## Verification evidence

- Full .NET Release suite: 362 passed, 5 existing opt-in integration tests skipped, 0 failed (367 total). Includes the new isolated SQL integration test with `NIFTY_SYNC_SQL_TEST=1`; a uniquely named `NiftySyncTest_*` LocalDB database was created and removed, never production SQL.
- Targeted backend suite: 76 passed, covering preview boundaries, presets, invalid symbols, authorization, concurrent-job rejection, restart/cache/checkpoint behavior, partial responses, historical validation, rate limits, token behavior and no retry on sync HTTP 403.
- Full Angular suite: 57 passed across 12 files. New sync component: 8 tests, including request scope, consent, unverified dates, conflict/IP messages, cancel/resume and parent refresh.
- Python inference regressions: 17 passed, 1 skipped (existing optional test); existing Starlette/httpx deprecation warning. Python source/model behavior was not changed.
- Browser: real SQL previews on BEL Intelligence Replay and Market Data both returned 233 actionable candles; unchecked consents and disabled Start verified. Replay date/time preserved. Initial history was empty; two later locally authorized attempts appeared during verification and both blocked at IP_MISMATCH before broker login or SQL changes. Browser tests submitted no jobs and retained this history. Screenshots: `output/MarketDataSync/bel-sync.png`, `market-data-sync.png`, and `*-blocked-history.png`.
- Actual preview: BEL 1m expected 375 / valid 246 / missing 128 / invalid 1. BEL, NIFTY, BANKNIFTY and PSE 5m each expected 75 / valid 49 / missing 26 / invalid 0. All calendar dates verified.
- Final Release solution build: 0 warnings, 0 errors. Angular production build passed. After final small changes, the affected backend suite again passed 76 tests including isolated SQL; the final Angular component suite passed all 8.
- Integrity comparison passed: all six SQL table row hashes/counts unchanged, including 500,019 candles, 6 collection statuses, 1 live status, 37 prediction-history rows, 0 paper signals and 6 migration records. All 207 inspected protected artifact/data files retained identical hashes. Evidence: `output/MarketDataSync/integrity-before.json` / `integrity-after.json`. Build/test logs: `tmp/sync-*.log`.

## Files

New .NET: `Application/MarketDataSync.cs`; `Infrastructure/FileMarketSyncStore.cs`, `HistoricalRepairRepository.cs`, `SyncResponseCache.cs`; API `Hubs/MarketSyncWorker.cs`, `Controllers/MarketSyncController.cs`; `Tests/MarketSyncTests.cs` (under existing backend project directories).

Updated .NET: API Program DI, shared minute replay scorer visibility for reuse, historical completed-cutoff/serialization/coverage behavior, historical client strict 403 switch, SmartAPI regression tests. New Angular: `market-sync.component.ts/html/css/spec.ts`. Existing BEL Intelligence TS/template and Market Data status component import the shared dialog. User guide and V3 tracker updated. Existing uncommitted changes were retained.

## Remaining limitations

No authenticated sync, production repair or successful post-recovery model inference was executed in this development verification. Both recorded runtime attempts stopped on network preflight. The registered-IP/network discrepancy and provider access still require operator resolution. Missing historical volume and provider-unavailable bars remain unavailable. Startup detection is not a live recovery scheduler. Job files are local to this API installation; multi-host deployment needs a coordinated execution store and identity-based authorization. Runtime and safe rejection evidence: `output/MarketDataSync/api-verification.json`; final results are also recorded in the permanent tracker.
