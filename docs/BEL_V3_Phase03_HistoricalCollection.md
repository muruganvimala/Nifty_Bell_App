# BEL V3 Phase 3 — Historical collection preflight

Status on 2026-12-29: **RECOVERY PASS COMPLETED — coverage verified with documented gaps**. Period 2024-01-01 through 2026-12-28 IST. Approved pilot, production, connectivity check and recovery pass executed. See final Phase 3B results below.

## Calendar and collection plan

Phase 2A's calendar covers December 2024 onward. The 2024 preflight estimate uses official cash holidays [CMTR59722](https://nsearchives.nseindia.com/content/circulars/CMTR59722.pdf), amendments [CMTR60338](https://nsearchives.nseindia.com/content/circulars/CMTR60338.pdf), [CMTR61518](https://nsearchives.nseindia.com/content/circulars/CMTR61518.pdf) and [CMTR64960](https://nsearchives.nseindia.com/content/circulars/CMTR64960.pdf). January 20 was a full session, January 22 a holiday. March 2 and May 18 had two separate continuous windows (09:15–10:00 and 11:30–12:30 IST) [MSD60677](https://nsearchives.nseindia.com/content/circulars/MSD60677.pdf), [MSD61893](https://nsearchives.nseindia.com/content/circulars/MSD61893.pdf). November 1 Muhurat ran 18:00–19:00 [CMTR64628](https://nsearchives.nseindia.com/content/circulars/CMTR64628.pdf). October 12 was a mock session [CMTR64494](https://nsearchives.nseindia.com/content/circulars/CMTR64494.pdf). For 2025–26 the estimate uses the Phase 2A generated calendar including budget and Muhurat sessions, CAS1 and CAS2. Daily instrument eligibility and index publication cadence remain uncertain as recorded in Phase 2A. The estimate is provisional until the runtime calendar supports all windows and the historical provider's coverage has been tested.

Read-only SQL rows were validated using the Phase 2B validator. The companion [plan JSON](BEL_V3_Phase03_PreflightPlan.json) lists date chunks with absent expected starts, capped at 30 calendar days for 1m and 100 for 5m. It is a planning estimate, not an executable request manifest.

| Instrument | Stored rows | Valid continuous starts | Expected starts | Missing expected starts | Missing date windows |
|---|---:|---:|---:|---:|---:|
| BEL 1m | 44,310 | 44,225 | 275,485 | 231,260 | 33 |
| BEL 5m | 8,967 | 8,895 | 55,097 | 46,202 | 11 |
| NIFTY 5m | 8,994 | 8,990 | 55,355 | 46,365 | 11 |
| BANKNIFTY 5m | 8,987 | 8,987 | 55,355 | 46,368 | 11 |
| PSE 5m | 9,095 | 9,095 | 55,355 | 46,260 | 11 |
| Total | 80,353 | 80,192 | 496,647 | 416,455 | 77 |

742 date sessions estimated for each pair, 122 observed dates, 620 entire dates absent. First BEL 1m 2026-07-01 13:25 IST. All 5m first 2026-07-01 09:15 IST. Last starts 2026-12-24 15:29 and 15:25 IST respectively. NIFTY 1m (1,875 rows) is outside the requested pairs. Index missing counts are observation-envelope estimates and do not certify absent provider publications. July 1 has 250 absent BEL 1m slots; November 8 has 55 BEL 1m and 11 BEL 5m absent slots, and 14 nominal 5m slots per index. December 28 is absent for all requested pairs (375 BEL minutes and 75 slots per 5m pair). Phase 2B found 8,845 exact BEL OHLCV aggregates, 157 auction candidates, four unknown NIFTY rows and zero duplicates/invalid OHLC; the current SQL population matches those counts.

77 initial requests before splitting blocked dates or targeted gap requests, with retries excluded. At 40/minute the theoretical minimum is about two minutes; allow roughly 5–15 minutes provisionally with network and database latency, with longer duration for throttling or failures. Estimate 100–300 MB incremental SQL plus response archive space, to be recalculated from measured pilot bytes. Actual retention may reduce coverage and unresolved index slots must not trigger repeated requests.

## Provider and environment

- All five User Secrets keys present (SQL, API key, client code, PIN, TOTP secret). No values displayed. SQL read-only connection established to the configured NiftyMarketData instance. SQL Express 10.50.4000.0, allocated data 13 MB and log 5.5625 MB. C: 25.1 GB and D: 224.1 GB free. Default checkpoint and raw archive directories passed a temporary create/write/delete probe. Actual SQL growth and archival capacity should be confirmed during the pilot.
- Fresh unauthenticated instrument-master retrieval returned exactly one NSE entry with numeric token each for BEL-EQ (cash), Nifty 50, Nifty Bank and Nifty PSE (AMXIDX). Historical token continuity still requires pilot evidence. No instrument master files overwritten.
- [SmartAPI documentation](https://smartapi.angelone.in/docs/ResponseStructure) confirms request windows, OHLCV response and rate-limit HTTP 403 behavior. Maximum request span is not a retention guarantee. [Provider moderator statement](https://smartapi.angelone.in/smartapi/forum/topic/5671/asking-for-static-ip-for-getting-api-for-historical-data) states static IP applies to all app types. Current account whitelist, entitlement and historical retention require an authenticated pilot. Preserve 2/sec, 40/minute, 2000/hour.
- Phase 2B's BEL corporate-action ledger documents dividends and no discovered capital adjustment within the requested period. Provider adjustment semantics remain unverified. Compare raw daily price scale with official NSE bhavcopy and inspect ex-dividend boundaries. Preserve as-received prices, no automatic factors.

## Execution blockers from source inspection

1. `SmartApiInstrumentResolver.ResolveAsync` currently rejects any symbol other than NIFTY. `BelUniverse.Resolve` already implements the required identities; integrate it into the durable resolver without breaking NIFTY-only callers. The older BEL endpoint bypasses durable checkpoints.
2. `compile_nse_sessions.py` begins December 2024 and has single-window calendars. Extend the runtime calendar to 2024 and handle both split sessions without accepting the intervening break. Reconcile generated .NET/Python/Angular calendars and version the checkpoint identity.
3. `HistoricalBackfill.ToProviderRange` derives endpoints from calendar chunk boundary dates, which can be closed. Use first and last actual expected slots. The executor currently treats any existing timestamp as coverage; apply quality validation to persisted records and distinguish nominal index slots. The rate-limit client treats all HTTP 403 as permanent, while provider documentation also uses 403 for throttling. Distinguish explicit rate-limit rejection from entitlement errors before production collection.

## Approval gate and proposed pilot (original preflight)

Proposed memory-only sample: 2024-02-08–09 and 2025-03-10–11 IST, across all five requested pairs (10 candle requests maximum before retries). These dates surround BEL dividend ex-dates. Resolve current instruments, authenticate once as needed, retain raw responses in memory for validation, check UTC timestamps, OHLCV, cross-interval agreement, NSE daily references and historical identity. Use an isolated invocation of the existing historical client with persistence and live workers disabled. Stop on entitlement failure or unavailable data, report actual coverage and adjustment limitations. Production backfill authorization must follow the pilot results. The above executor issues must be corrected and verified before using the durable production route.

## Integrity and status

SQL counts match Phase 2B/2C: MarketCandles 82,228; MarketCollectionStatuses 2; MarketLiveCollectorStatuses 1; PredictionHistory 12; BelPaperSignals 0; migration history 6. Protected data (183 files) SHA-256 `81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4` and models (10,143 files) `add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c` match baseline. Phase 4 remains pending. No training, calibration, model activation, live WebSocket or orders. NO_TRADE remains in force.

## Step 2 — actual authorized pilot result

The pilot-critical corrections extend the generated calendar to January 2024, include the official holiday amendments, January 20 session and November 1 Muhurat, and bump the calendar identity to v2. March 2 and May 18 intentionally remain blocked because the current calendar supports only a single continuous window. All three generated calendars were updated. The durable resolver now accepts BEL, BANKNIFTY and PSE using the existing BelUniverse validation, while preserving the original NIFTY resolver. Request boundaries now use the first expected candle start and the final expected candle completion, including when date chunks start/end on a closed day. `HistoricalCollectionTests.PilotCalendarAndClosedBoundaryAreCorrect` verifies the dates and bounds. The isolated `tools/BelHistoricalPilot` runner binds the API's configuration and User Secrets, uses existing authentication, universe resolution, historical client, limiter and archive, and registers no persistence or workers. Command executed from the .NET root: `dotnet run --project tools/BelHistoricalPilot/BelHistoricalPilot.csproj -c Release -- --approved-phase3-pilot`.

Authentication succeeded, JWT expiry 2026-12-29 18:30 UTC. Successful responses from all requested instruments on both approved date windows. Ten historical requests, zero failed responses, 2,700 raw rows (2,700 valid). The runner exited successfully. Historical instrument identity is supported by the current master plus successful matching samples, but continuous token history across every date cannot be guaranteed from four sessions.

| Symbol | NSE token | Interval | Feb 8–9 2024 expected / received | Mar 10–11 2025 expected / received |
|---|---|---|---:|---:|
| BEL | 383 | 1m | 750 / 750 | 750 / 750 |
| BEL | 383 | 5m | 150 / 150 | 150 / 150 |
| NIFTY | 99926000 | 5m | 150 / 150 | 150 / 150 |
| BANKNIFTY | 99926009 | 5m | 150 / 150 | 150 / 150 |
| PSE | 99926024 | 5m | 150 / 150 | 150 / 150 |

Independent audit of the 10 files under `%LOCALAPPDATA%/NiftyPrediction/historical-raw/phase3-pilot` (216,352 bytes) confirmed all timestamps carry +05:30 and align with regular session starts, 375 or 75 per session. Existing parser normalized all accepted timestamps to UTC. Zero duplicate starts, invalid OHLCV or out-of-session rows. All 1,800 BEL observations have positive measured volume. All 900 index observations have zero volume (index volume unavailable). The 300 BEL 5m buckets match 1m aggregation exactly across timestamp, OHLC and volume; maximum absolute price and volume discrepancy zero. Archived request bounds and instrument mapping are recorded alongside original successful provider JSON; no auth tokens or request headers are archived.

### Daily exchange comparison and adjustment evidence

Official public daily NSE files were retrieved in memory for the four sessions. Old format `https://nsearchives.nseindia.com/content/historical/EQUITIES/2024/FEB/cm08FEB2024bhav.csv.zip` and `cm09FEB2024bhav.csv.zip`; new format `https://nsearchives.nseindia.com/content/cm/BhavCopy_NSE_CM_0_0_0_20250310_F_0000.csv.zip` and `20250311`. Values below compare the provider's regular-session aggregate to the exchange's daily reporting population. Daily CLOSE is not necessarily the last traded price.

| Date | Intraday aggregate O/H/L/C | NSE O/H/L/C (last) | Intraday volume / NSE total |
|---|---|---|---:|
| 2024-02-08 | 182.20 / 187.05 / 181.75 / 185.90 | 182.20 / 187.10 / 181.75 / 184.80 (185.30) | 29,042,242 / 29,094,709 |
| 2024-02-09 | 185.50 / 185.70 / 176.55 / 180.80 | 185.50 / 185.70 / 176.50 / 180.65 (180.90) | 20,972,519 / 21,081,134 |
| 2025-03-10 | 278.65 / 283.47 / 271.55 / 272.29 | 278.60 / 283.47 / 271.55 / 272.33 (272.29) | 20,839,298 / 20,986,855 |
| 2025-03-11 | 271.85 / 278.50 / 269.05 / 277.58 | 271.95 / 278.50 / 269.05 / 277.18 (277.58) | 20,752,759 / 20,980,143 |

Both dividend boundaries retain comparable contemporaneous unadjusted price scale; small differences in opening, extrema, final price and volume remain. These are not evidence of a capital adjustment factor. Daily volumes exceed continuous provider totals and can include different reporting windows. The sample does not establish universal provider split/bonus or dividend adjustment semantics. Keep as-received raw prices and global price-basis status UNVERIFIED. Retention is demonstrated for these exact sessions, not the entire three-year range.

### Verification and remaining production gates

- Targeted .NET SmartAPI, historical collection and effective calendar tests: 56 passed, 0 failed (Release compilation succeeded), including three durable resolver identity cases.
- Python calendar and historical-quality tests: 23 passed, 0 failed.
- After pilot: 82,228 SQL candles, 2 collection statuses, 1 live collector status, 12 predictions, 0 paper signals, 6 migration rows, 0 SQL pilot-period candles. Data and model tree hashes identical to the preflight values. No orders, WebSocket or migrations.
- Before full collection: support split sessions March 2 and May 18 across calendar and validators (currently deliberately blocked), reconcile the executable plan, distinguish explicit HTTP 403 rate-limit errors from entitlement failures, and prevent invalid existing rows or nominal index-envelope gaps from being misrepresented as complete or repeatedly requested. The two known 2026 recovery gaps remain uncollected. No production backfill was authorized or executed.
- Separate explicit approval is required for full historical collection. Phase 3 remains in progress, Phase 4 remains pending.

## Step 3 — authorized production pass, 2026-12-29

### Preflight corrections and tests

- Reopened NSE official circulars [MSD60677](https://nsearchives.nseindia.com/content/circulars/MSD60677.pdf) and [MSD61893](https://nsearchives.nseindia.com/content/circulars/MSD61893.pdf). Both split dates have 09:15–10:00 and 11:30–12:30 IST continuous windows. The generated calendar v3 carries both windows. .NET `NseCalendar.Windows/Contains`, historical parser and `ExpectedStarts`, Python quality grid and minute completion validation, and Angular session minute count now respect the break. Special sessions receive isolated date chunks. Existing price-session restrictions remain in place.
- `SmartApiHistoricalCandleClient` classifies explicit HTTP 403 rate-limit messages as transient and ambiguous or entitlement-related 403 as permanent. Bounded retries use the existing shared limiter and jitter. Provider documentation was inaccessible at direct recheck, so the previous documented caps and conservative limits were retained. No rate limit increase.
- The durable executor and planning endpoint validate already stored candles before counting coverage. Missing ranges skip fully covered dates and use first missing start/last missing completion. Actual persisted rows are re-read after insertion before marking a chunk complete. EF repository releases tracked candle entities after committed batches. Existing unique index and no-overwrite upsert retained.
- Isolated production runner `tools/BelHistoricalPilot/ProductionCollection.cs` verifies configured and actual SQL instance/database, no pending migration, validates archived pilot provenance and coverage, then uses existing historical client, SQL repository, status store and file checkpoints. It executes approved symbols sequentially, exits on permanent provider rejection and does not instantiate live workers. The exact commands were `dotnet run --project tools/BelHistoricalPilot/BelHistoricalPilot.csproj -c Release -- --production-plan` followed by `dotnet run --no-build --project tools/BelHistoricalPilot/BelHistoricalPilot.csproj -c Release -- --approved-phase3-production`. Persistent output in [BEL_V3_Phase03_Collection_Run.log](BEL_V3_Phase03_Collection_Run.log).
- Targeted .NET tests 57 passed, zero failed, Release compilation succeeded. Python calendar/quality tests 25 passed, including both split-date grids. No full model or Angular suite was requested in this phase. No database migration.

Actual preflight valid rows 80,192, expected 496,647 slots, 2,700 valid pilot rows reusable. After pilot reuse, 413,755 missing slots and 149 planned requests (BEL 1m 45, BEL 5m 24, BANKNIFTY 27, NIFTY 27, PSE 26). SQL target verified. Pilot import inserted 2,700, duplicate zero. Authentication succeeded. Production collection stopped on an ambiguous non-transient HTTP 403 during NIFTY chunk 2025-10-22 through 2026-01-29. Returned exit code 3, no resubmission. Provider error code/message were not retained by the runner; exact cause cannot be established. 113 successful raw archives (28,110,307 bytes) excluding the 10 pilot files. Actual successful response counts: BANKNIFTY 27, BEL 1m 45, BEL 5m 24, NIFTY 17. PSE production requests never started. The single-process limiter remains 2/sec, 40/minute, 2000/hour.

| Job | Inserted excluding pilot | Duplicate rows skipped | Completed chunks | Result |
|---|---:|---:|---:|---|
| BANKNIFTY 5m | 45,902 | 5,995 | 18/23 | partial coverage |
| BEL 1m | 229,009 | 1 | 46/49 | partial coverage |
| BEL 5m | 45,902 | 0 | 23/23 | complete |
| NIFTY 5m | 33,215 | 0 | 14/23 | HTTP 403 stop |
| PSE 5m | 0 | 0 | 0 | not started |

### Final read-only SQL audit after the stopped pass

Full machine-readable evidence [BEL_V3_Phase03_ActualCoverage.json](BEL_V3_Phase03_ActualCoverage.json). Total SQL candles **438,956**, increase **356,728** (354,028 production rows plus 2,700 pilot). Requested pair valid continuous/special coverage **436,920/496,647 (87.97%)**, missing **59,727** nominal slots. All timestamps UTC; zero duplicate records or invalid OHLCV amongst accepted rows. Four pre-existing unknown-quality NIFTY rows outside session remain excluded; 157 pre-existing BEL auction candidates preserved. 436,464 regular continuous and 2,331 special continuous rows across all SQL symbols and intervals, including 1,875 existing NIFTY 1m rows outside the approved pairs.

| Pair | First / last date IST | Observed / complete sessions (742 expected) | Raw SQL rows | Valid | Expected | Missing |
|---|---|---:|---:|---:|---:|---:|
| BEL 1m | 2024-01-01 / 2026-12-28 | 742 / 738 | 274,819 | 274,734 | 275,485 | 751 |
| BEL 5m | 2024-01-01 / 2026-12-28 | 742 / 742 | 55,169 | 55,097 | 55,097 | 0 |
| BANKNIFTY 5m | 2024-01-01 / 2026-12-28 | 742 / 655 | 55,189 | 55,189 | 55,355 | 166 |
| NIFTY 5m | 2024-01-01 / 2026-12-24 | 572 / 486 | 42,509 | 42,505 | 55,355 | 12,850 |
| PSE 5m | 2024-02-08 / 2026-12-24 | 126 / 82 | 9,395 | 9,395 | 55,355 | 45,960 |

All first starts at 09:15 IST, last 1m at 15:29 and last 5m at 15:25. NIFTY missing 170 whole observed-calendar dates, PSE 616, BEL and BANKNIFTY none. Exact BEL 1m-to-5m OHLCV parity 54,946/54,946 comparable buckets; 151 uncomparable due to missing minute input, zero discrepancies. All 55,097 BEL five-minute starts have BANKNIFTY 55,096 (one missing), NIFTY 42,410 and PSE 9,195 matching context observations. Index volume zero remains unavailable. Index nominal missing slots include CAS1 late-session publication uncertainty and should not automatically be retried.

July 1 2026 recovered all 250 absent BEL minutes (375/375). November 8 recovered all 55 BEL 1m and 11 BEL 5m slots. Both split sessions recovered all 105 BEL minutes and 21 BEL/BANKNIFTY/NIFTY five-minute starts. December 28 BEL complete. 751 remaining BEL minutes are January 1 2025 (250), June 2 2025 (250), July 2 2025 (250), July 31 2025 (one zero-volume row rejected). Raw archive analysis shows the three 250-minute gaps each arose in a 30-day response returning exactly 8,000 rows starting at 13:25 on the first trading date and ending at the final session close. This is direct evidence of a provider response row ceiling/truncation pattern, beyond the documented date-span cap. Future request planning must cap the expected rows below 8,000 and recover only missing ranges. No second pass was attempted. Remaining July 31 volume needs review, not synthetic filling. BANKNIFTY has one missing July 19 2024 slot in addition to 165 nominal 2026 gaps. Corporate-action ledger reviewed through Dec 24 2026, no discovered capital action in that range, 7 dividend events. December 25–28 is outside verified ledger coverage; entire requested range status UNVERIFIED_RANGE and provider price basis UNVERIFIED. No price adjustments applied. The pilot daily-reference evidence remains valid for its four sample sessions.

SQL counts MarketCandles 438,956, MarketCollectionStatuses 5, MarketLiveCollectorStatuses 1, PredictionHistory 12, BelPaperSignals 0, migration history 6. Original data 183 files SHA-256 `81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4`; models 10,143 files SHA-256 `add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c`, both unchanged. No live WebSocket, orders, training, feature dataset replacement, or schema changes. NO_TRADE / RESEARCH_ONLY preserved.

**Phase 3 BLOCKED, Phase 4 NOT READY.** Persistent checkpoints retained for exact resume after the 403 cause is established, sanitized provider error capture improved and the observed row ceiling handled. Do not automatically request unavailable nominal index slots again. Acquisition remains incomplete, particularly PSE/NIFTY. No automatic restart scheduled.

## Phase 3A — Offline recovery preparation

Status 2026-12-29: **BLOCKED — awaiting restored provider access and separate authorization**. No authenticated requests, SQL writes or collection performed in Phase 3A. Phase 3 remains incomplete.

### HTTP 403 diagnosis

The production execution log records HTTP 403 with `transient=False`, exit 3. NIFTY checkpoint failed on chunk 2025-10-22–2026-01-29. Its last successful archived response covered the October 21 special session, received around 00:17:51 UTC. Initial token expiry was 18:30 UTC that day, so the scheduled expiry was still many hours away. Provider-side token invalidation is not ruled out. The old runner did not retain the rejected response body or provider error code. The precise cause cannot be identified. [SmartAPI rate-limit documentation](https://smartapi.angelone.in/docs) lists 2/sec, 40/min and 2000/hour for historical candles and explicitly documents rate-limit HTTP 403. It also specifies limits by client code. The original runner used one shared in-process semaphore and sliding-window admission queue for all candle requests, including retries. Its 113 successful archive receipt timestamps spanned 220.13 seconds; maximum observed receipt counts 3/second, 41/minute and 113/hour. Receipts occur after variable network latency, and therefore do not prove that dispatch exceeded the rate limiter. Other processes using the same account are outside that limiter. Throttling, whitelist/entitlement rejection and other access failures remain possible; no confirmed cause or restored access.

The historical client now records UTC dispatch time, symbol, interval, requested bounds, attempt, rejection status/classification and response elapsed time. Explicit rate-limit failures remain bounded; ambiguous 403 and IP/entitlement failures stop the job. The isolated runner logs these events, and prints only allowlisted provider error codes. No headers, tokens or credentials are printed. The single-check mode uses one historical attempt, with no automatic historical retry. The original logs and checkpoints remain intact.

### Response truncation and repair

Read-only archive audit found 3 BEL one-minute responses of exactly 8,000 raw rows, each first returning 13:25 instead of 09:15 at the start of a 30-day range: 2025-01-01, 2025-06-02 and 2025-07-02. Each scheduled population is 8,250. All valid archived keys across the production and pilot files already exist in SQL; zero valid archived keys need reimport. The one 2025-07-31 09:15 candle has OHLC 379.00/382.40/378.80/381.65 but reported zero volume. The next four 1m volumes sum to 812,399, exactly the reported five-minute volume, while prices do move on the first minute. This supports an upstream volume anomaly or reporting convention, not an independently measured minute volume. The row remains quarantined in the raw archive. One targeted retrieval is planned for review; no fabricated volume or overwrite.

- `HistoricalCollectionPlanning.cs` accepts `MaximumExpectedRows`, default 6,000 and configurable from 375 to 6,000. It caps the actual expected calendar slots before extending each chunk, retaining provider date limits and separate special-session dates. The cap and index deferral policy form part of configuration identity, so old checkpoint documents remain untouched.
- `HistoricalBackfill.cs` plans exact missing runs using expected starts, splits at covered slots and enforces the row cap. A provider response is scoped to the half-open requested interval before persistence. Valid existing SQL rows determine coverage; incomplete responses remain failed and are only retried through a subsequent authorized run. The parser logs a warning upon observing the 8,000-row ceiling. The three existing 250-slot holes can therefore be repaired without requesting the 8,000 stored rows again.
- The recovery runner defers already-observed index tail gaps after BEL's shortened close, keeping them in the nominal missing count while withholding repeat requests. Entire unobserved dates and genuine in-session gaps remain actionable. The existing SQL unique index prevents duplicates; full chunks are skipped based on validated SQL coverage even when row-cap identity changes. Raw archives and original v3 checkpoints are kept. The isolated connectivity archive, if present after separate authorization, is validated and reused by the subsequent production run.
- `MarketData:HistoricalMaximumExpectedRows` controls the isolated runner. The API plan/backfill DTOs expose `maximumExpectedRows`. No database or model schema changes.

### Read-only recovery plan

Actual production runner dry run against verified SQL target generated [BEL_V3_Phase03A_RecoveryPlan.log](BEL_V3_Phase03A_RecoveryPlan.log) with exact request ranges. No provider access.

| Pair | Valid SQL | Nominal missing | Deferred uncertain index tail | Actionable slots | Planned requests |
|---|---:|---:|---:|---:|---:|
| BEL 1m | 274,734 | 751 | 0 | 751 | 4 |
| BEL 5m | 55,097 | 0 | 0 | 0 | 0 |
| BANKNIFTY 5m | 55,189 | 166 | 165 | 1 | 1 |
| NIFTY 5m | 42,505 | 12,850 | 160 | 12,690 | 8 |
| PSE 5m | 9,395 | 45,960 | 55 | 45,905 | 24 |
| Total | 436,920 | 59,727 | 380 | 59,347 | 37 |

Exact BANKNIFTY and NIFTY genuine gap 2024-07-19 11:15 IST. BEL three missing prefixes plus July 31 minute. NIFTY and PSE absent session ranges listed in plan. 37 is the planning estimate before the separately authorized connectivity check, which can reduce the later plan by its valid returned observations. All requests retain the conservative cap and rate limit. No automatic retry of deferred or unresolved zero-volume observations. A missing provider response remains a failed/review item.

### Controlled resume gate

After the account owner confirms restored access and explicitly authorizes the connectivity check, run from .NET root `dotnet run --project tools/BelHistoricalPilot/BelHistoricalPilot.csproj -c Release -- --approved-phase3a-connectivity`. It resolves NIFTY and requests one completed 5m session 2025-10-23 (75 expected), with one historical attempt, no SQL writes, and an isolated successful raw response archive. Stop on any unexplained 403 or failure. After successful verification and separate resume authorization, run the production runner with `--approved-phase3-production` and capture persistent logs. It rechecks SQL and recalculates actionable ranges, preserves old checkpoints and uses one shared limiter. Do not start this command until authorized.

### Verification

- Targeted .NET collection, SmartAPI and effective calendar tests: 63 passed, 0 failed. New regression covers simulated archived 8,000 of 8,250 rows, one missing-only retrieval of 250 rows without duplicates, configured cap and index tail policy, explicit throttle retry versus unknown/entitlement 403 stop. Release compilation succeeded. No authenticated requests.
- SQL counts unchanged: candles 438,956, collection statuses 5, live status 1, predictions 12, paper signals 0, migrations 6. Fresh grouped counts and zero duplicate groups verified. Previous audited 54,946 exact BEL cross-interval comparisons, 151 uncomparable, zero mismatches and four pre-existing Unknown rows remain the actual baseline. No additional candles collected during 3A.
- Protected data 183 files `81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4` and models 10,143 files `add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c` match existing baseline. Corporate-action ledger and price-basis status remain unchanged and unverified for the full requested range.

Phase 4 remains NOT READY. NO_TRADE and RESEARCH_ONLY remain enforced. No orders, live collection, retraining, dataset replacement or migrations. No automatic restart scheduled.

## Phase 3B — Verified final collection results, 2026-12-29

The separately authorized connectivity diagnostic succeeded on NIFTY 2025-10-23 (75/75, provider SUCCESS, empty error code, one historical attempt), [connectivity log](BEL_V3_Phase03B_Connectivity.log). The subsequent authorized recovery ran `dotnet run --no-build --project tools/BelHistoricalPilot/BelHistoricalPilot.csproj -c Release -- --approved-phase3-production` using the existing checkpoints, 6,000 expected-row cap, explicit index-tail deferral and quality-gated insert-only repository. [Recovery execution log](BEL_V3_Phase03B_Recovery_Run.log). The process exited 0 and completed the requested pass; incomplete coverage remains visible as failed/review chunks.

All 37 planned historical requests dispatched once (BANKNIFTY 1, BEL 1m 4, NIFTY 8, PSE 24). Zero HTTP rejection events, 403 or retries. Dispatches spanned 84.96 seconds; observed sliding maxima 2/second, 32/minute, 37/hour, within the conservative shared limits. All 37 successful raw responses archived (4,709,884 bytes, 59,277 raw rows). Parser excluded five out-of-session rows; exact request bounds excluded adjacent inclusive-end bars; one BEL zero-volume row was rejected. No invalid OHLC, timestamps or duplicate rows in the newly parsed responses. The 75 connectivity rows were reused; pilot duplicate keys 2,700 skipped, production recovery duplicate inserts zero.

| Instrument | Inserted from recovery | Archived connectivity import | Valid final / expected | Remaining | Complete sessions / 742 |
|---|---:|---:|---|---:|---:|
| BEL 1m | 750 | 0 | 275,484 / 275,485 | 1 | 741 |
| BEL 5m | 0 | 0 | 55,097 / 55,097 | 0 | 742 |
| BANKNIFTY 5m | 0 | 0 | 55,189 / 55,355 | 166 | 655 |
| NIFTY 5m | 12,612 | 75 | 55,192 / 55,355 | 163 | 655 |
| PSE 5m | 45,903 | 0 | 55,298 / 55,355 | 57 | 696 |
| Total | 59,265 | 75 | 496,260 / 496,647 | 387 | — |

Final SQL total **498,296** candles (increase 59,340 since Phase 3A), 99.922% of the approved pair nominal expected population. All requested pairs have observed records on all 742 scheduled dates, first 2024-01-01 09:15 IST, last 2026-12-28 15:29 IST (BEL 1m) or 15:25 IST (all 5m). Full independent read-only inventory [BEL_V3_Phase03B_FinalCoverage.json](BEL_V3_Phase03B_FinalCoverage.json). Classification across SQL includes 495,413 continuous, 2,722 special continuous, 157 existing auction candidates and four existing Unknown outside-session NIFTY rows. Zero duplicate keys and zero structurally invalid OHLCV among accepted rows, all four legacy quality rejects preserved. Existing NIFTY 1m 1,875 rows outside approved pairs unchanged.

### Residual availability and quality

- BEL 1m 2025-07-31 09:15 IST remains unavailable as valid input. The targeted response again contains zero volume on that price-moving minute; the following 09:16 candle was already valid. Raw archived; no replacement, imputation or manufactured volume. All three 250-minute truncated prefixes recovered.
- Each index lacks the same 2024-07-19 11:15 IST start, despite BEL's valid 5m candle. Targeted BANKNIFTY/NIFTY responses returned the 11:20 adjacent candle only, and PSE's recovered historical range also omits 11:15. Cause unverified; no further requests made.
- The other 383 missing nominal slots are shortened-session late index-envelope slots (BANKNIFTY 165, NIFTY 162, PSE 56), including 2026-11-08 post-BEL-close availability. 380 were intentionally deferred from the recovery plan, three further missing nominal slots were observed on the newly collected November 8 index responses. Actual publication cadence remains uncertain. No missing BEL context from these late slots.
- BEL 5m aggregation independently compared 55,096 complete 1m buckets and all 55,096 match exactly across OHLCV. One bucket is uncomparable due to the zero-volume 1m anomaly. Maximum absolute difference across the comparable set is zero. Each required index matches 55,096/55,097 valid BEL five-minute starts (99.9982%), with the same July 19 missing slot. 741 complete BEL minute sessions; 742 complete BEL five-minute sessions. No interpolation or adjusted price transformation.

### Integrity and handoff

SQL counts: MarketCandles 498,296, MarketCollectionStatuses 6, MarketLiveCollectorStatuses 1, PredictionHistory 12, BelPaperSignals 0, migration history 6. Protected data tree (183 files) SHA-256 `81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4`; models (10,143 files) `add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c`, both unchanged. No code changes in this approved resume; previous targeted tests 63 passed. No model training, live collection, orders or migrations. Corporate-action ledger through 2026-12-24 and global provider adjustment convention remain unverified for the full scope. NO_TRADE / RESEARCH_ONLY remain enforced.

**Approved Phase 3 recovery pass completed, with 387 documented nominal missing slots.** All requested instrument populations extend across the three-year period; Phase 4 may begin a separately authorized research data-quality and eligibility phase with explicit exclusions for incomplete observations and uncertain price basis. No Phase 4 work or further collection started. Checkpoints and raw data retained, no automatic retry scheduled.
