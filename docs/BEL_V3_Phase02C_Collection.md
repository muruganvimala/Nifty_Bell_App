# BEL V3 Phase 2C — Durable historical collection

Updated 2026-12-29. This phase prepares collection only. No SmartAPI request or candle backfill was run. `NO_TRADE` and `RESEARCH_ONLY` remain unchanged.

## Implementation

- `backend/NiftyPrediction.Application/HistoricalCollectionPlanning.cs` defines provider-capped plans, the default BEL/context job matrix, unverified-calendar flags, stable calendar/configuration identities, and checkpoint/response-archive contracts.
- `backend/NiftyPrediction.Application/HistoricalBackfill.cs` executes a single symbol/interval job, resumes completed chunks, supports missing-only collection, checks returned plus already-persisted starts against effective calendar slots, and leaves partial chunks failed for a later retry. It preserves the old SQL status fallback for the earlier NIFTY checkpoint flow.
- `backend/NiftyPrediction.Application/HistoricalCandleQualityValidator.cs` rechecks incoming timestamps, requested dates, NSE session/alignment, finalization, OHLC, duplicate starts and volume before persistence. Continuous BEL volume must be positive and integral; index zero/null volume remains unavailable rather than fabricated.
- `backend/NiftyPrediction.Infrastructure/FileHistoricalCheckpointStore.cs` writes one atomically replaced JSON checkpoint per collection identity under `MarketData:HistoricalCheckpointPath` or `%LOCALAPPDATA%\NiftyPrediction\historical-checkpoints`.
- `backend/NiftyPrediction.Infrastructure/FileHistoricalRawResponseArchive.cs` stores successful raw provider JSON and non-secret request provenance under `MarketData:HistoricalRawArchivePath` or `%LOCALAPPDATA%\NiftyPrediction\historical-raw`. The archive is content-addressed and does not contain request headers, JWTs or credentials.
- `backend/NiftyPrediction.Infrastructure/SmartApiHistoricalCandleClient.cs` archives successful provider payloads before parsing/persistence. Existing NSE session, interval, timestamp and OHLC parsing remains the acceptance gate.
- `backend/NiftyPrediction.Infrastructure/HistoricalRequestRateLimiter.cs` retains the singleton shared 2/sec, 40/minute and 2000/hour limits and now uses bounded jittered backoff.
- `backend/NiftyPrediction.Infrastructure/SmartApiHistoricalCandleClient.cs` treats 401 as refreshable, 429/timeout/5xx as transient, and 403 as a permanent entitlement/configuration failure. Permanent failures stop the remaining chunks.
- `nifty/Controllers/MarketCollectorController.cs` supports read-only `POST /api/market/collector/plan`, collection through the existing backfill route, `MissingOnly`, and `GET /api/market/collector/checkpoints/latest`. Existing `GET /status` includes chunk counts, percent, elapsed time and expected slots.
- `nifty/Program.cs` registers local checkpoint and raw-response stores. No EF entity, migration or database schema changed.

Default plan pairs are BEL one-minute and five-minute plus NIFTY, BANKNIFTY and PSE five-minute. Explicit symbol/interval selections are supported. Requests are split into inclusive date ranges of at most 30 days for one-minute and 100 days for five-minute. Chunk boundaries do not overlap. Dates outside the Phase 2A verified schedule are placed in separate blocked chunks; known portions of a broader range remain plannable. Completion percentage is weighted by expected regular-session slots, with planned/completed chunk counts reported separately.

Chunk identity includes provider contract version, calendar version, symbol, interval and date bounds. Completed chunks are skipped after restart. Running chunks are retried. Upsert uses the existing unique candle index, so overlapping provider rows are idempotent. A chunk is complete only when every expected regular-session start is already in SQL or returned in the current response. Partial provider results remain failed; no candles are filled or interpolated. Missing-only mode asks only for chunks that still have expected starts absent from SQL, then safely upserts a full provider chunk if necessary.

The raw response archive is separate from SQL. It preserves original successful response JSON, resolved instrument identity, endpoint path, interval, requested bounds and receipt time. It does not adjust prices. The existing candle table does not have per-row provider provenance fields; archive linkage is currently by request metadata and content hash, not a new SQL key.

## Plan and execution commands

Start the API only when an authorized collection window is approved. These commands are examples and were not run in this phase.

```powershell
$base = 'http://localhost:5069'

# Read-only planning for roughly three years through the latest stored period.
$plan = Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/plan" `
  -ContentType 'application/json' `
  -Body '{"fromDate":"2023-12-25","toDate":"2026-12-24"}'
$plan | ConvertTo-Json -Depth 8

# Read-only targeted gap plans, based on SQL and the effective calendar.
Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/plan" `
  -ContentType 'application/json' `
  -Body '{"fromDate":"2026-07-01","toDate":"2026-07-01","symbols":["BEL"],"intervals":["ONE_MINUTE"],"missingOnly":true}'
Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/plan" `
  -ContentType 'application/json' `
  -Body '{"fromDate":"2026-11-08","toDate":"2026-11-08","symbols":["BEL"],"intervals":["ONE_MINUTE","FIVE_MINUTE"],"missingOnly":true}'

# Actual execution commands, only for a later authorized phase.
Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/backfill" -ContentType 'application/json' `
  -Body '{"symbol":"BEL","interval":"ONE_MINUTE","fromDate":"2023-12-25","toDate":"2026-12-24","missingOnly":true}'
Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/backfill" -ContentType 'application/json' `
  -Body '{"symbol":"BEL","interval":"FIVE_MINUTE","fromDate":"2023-12-25","toDate":"2026-12-24","missingOnly":true}'
Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/backfill" -ContentType 'application/json' `
  -Body '{"symbol":"NIFTY","interval":"FIVE_MINUTE","fromDate":"2023-12-25","toDate":"2026-12-24","missingOnly":true}'
Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/backfill" -ContentType 'application/json' `
  -Body '{"symbol":"BANKNIFTY","interval":"FIVE_MINUTE","fromDate":"2023-12-25","toDate":"2026-12-24","missingOnly":true}'
Invoke-RestMethod -Method Post -Uri "$base/api/market/collector/backfill" -ContentType 'application/json' `
  -Body '{"symbol":"PSE","interval":"FIVE_MINUTE","fromDate":"2023-12-25","toDate":"2026-12-24","missingOnly":true}'

Invoke-RestMethod -Uri "$base/api/market/collector/status"
Invoke-RestMethod -Uri "$base/api/market/collector/checkpoints/latest"
```

The default three-year example includes dates before the currently verified calendar begins in December 2024. The planner returns those days as blocked and does not send them to the provider. A later calendar extension is required to collect them. November 8 plan output identifies special-session expected slots, but provider retention/availability is still unknown.

## Verification

- .NET targeted SmartAPI, collection and calendar tests: **51 passed**.
- .NET Release functional suite: **300 passed, 1 skipped, 0 failed**. Existing performance-only benchmark cases were excluded. The isolated journal persistence rehearsal was skipped because it requires a separate writable SQL test database.
- Release build: **success, 0 warnings, 0 errors**.
- Python Phase 2A/2B calendar and historical-quality suite: **23 passed**.
- No Angular source was changed. Python source, datasets and model files were not changed.
- Read-only SQL counts after implementation: MarketCandles 82,228; MarketCollectionStatuses 2; MarketLiveCollectorStatuses 1; PredictionHistory 12; BelPaperSignals 0; migration history 6.
- Protected tree hashes match Phase 2B: data (183 files) `81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4`; models (10,143 files) `add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c`.
- No SmartAPI calls, live collector, historical collection, database writes, migration, retraining or model activation occurred.

## Limits and Phase 3 readiness

The collector has not been exercised against an actual Angel One account. Entitlement, static IP requirements, 3-year retention, historical adjusted-price behavior, July 1 minute retention and November 8 special-session retention remain unverified. Calendar coverage before December 2024 is unknown. Checkpoint storage is durable for restart on a single host; a multi-host deployment needs a shared transactional checkpoint/lease store before concurrent workers are allowed. Archive-directory ACL, disk capacity and retention policy should be confirmed before a long run. These are operational gates for Phase 3; this phase is offline verified only.
