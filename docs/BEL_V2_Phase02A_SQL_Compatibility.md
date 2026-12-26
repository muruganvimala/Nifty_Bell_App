# BEL V2 Phase 2A · SQL compatibility

2026-12-26 IST · Phase 2A complete. **Phase 2B has not started.** The paging incompatibility is resolved for the tested SQL Server. The forward script passed a parser check. Successful use of the physical journal, including its write path, remains unverified.

## Target and boundaries

Read-only checks confirmed DESKTOP-8IQS2SO\SQLEXPRESS123, NiftyMarketData, SQL Server 2008 R2 Express SP2 10.50.4000.0 and compatibility 100. The pre/post counts agree at 82,228 candles, 12 predictions and five migration records. Final status counts were two historical and one live. OBJECT_ID for dbo.BelPaperSignals returned NULL before and after. No create, migration application, installation, data modification, trading, live feed or model operation. No separate SQL test database was authorized or used.

The five applied suffixes are InitialMarketSchema, AddMarketCollectionStatuses, AddCollectionStatusUpdatedAt, AddLiveCollectorStatusAndCandleQuality and AddPredictionHistory. The only migration file without a corresponding history row is **20261226125046_AddBelPaperSignals**. Matching the context to its snapshot is separate from checking which migrations are installed.

## Compatibility audit

Scope covers database consumers, migrations, scripts and EF configuration of NseMcpApi.slnx. The unrelated Angular demo portfolio backend in the other project is outside the market solution.

| Surface | Evidence and action |
|---|---|
| BelPaperController and BelPaperJournal | Captured the original Skip/Take SQL using EF Core 8.0.22 ToQueryString before editing. SQL 2008 lacks [OFFSET/FETCH](https://learn.microsoft.com/en-us/sql/t-sql/queries/select-order-by-clause-transact-sql?view=sql-server-ver16). Phase 1 recorded errors 102 and 153. Fixed with TOP and parameterized ROW_NUMBER, including an ID tie-breaker on latest and settlement ordering. |
| Paper metrics | Performance and coverage formerly materialized every full journal entity. Both now stream untracked results asynchronously, aggregating on the application side. JSON is read through EF value converters. All-session summaries still read every row. Exact medians retain numeric returns and coverage retains distinct timestamps per session. |
| PredictionHistory | EfPredictionHistoryStore uses time bounds, prefix checks and TOP for limited history. BEL history uses a bounded date query and groups the result in .NET. The duplicate precheck in BelPredictionService compares local values. No persisted collection query requiring OPENJSON found. |
| Candles and history | EfMarketCandleRepository filters in SQL by symbol, interval and inclusive UTC range. Latest uses TOP. Backfill status reads and repository deduplication use ordinary scalar comparisons. The historical client parses payloads outside SQL. BelEarlyWarningService reads a session prefix through these repositories. BelPressure Skip/Take runs over local bars, not IQueryable. |
| DbContext and provider | MarketDataDbContext maps datetimeoffset and decimal columns plus JSON in nvarchar(max). Program.cs and MarketDataDesignTimeFactory use UseSqlServer. No provider or database compatibility change. EF8 can use [OPENJSON for collection parameters](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-8.0/breaking-changes). Recheck new collection filters before release. Changing a provider compatibility option alone would not fix paging. |
| Scripts and write shapes | Searched for OFFSET/FETCH, OPENJSON, STRING_AGG, JSON_VALUE, THROW, CREATE OR ALTER, DROP ... IF EXISTS and DATEFROMPARTS. No other executable use identified in reviewed production queries or forward scripts. SQL Server tests assert absence in captured reads. Offline command interception captured journal INSERT and UPDATE, including OUTPUT 1 and WHERE Id plus Revision. Opening the connection and executing writes were suppressed. This is not execution evidence for writes or for every possible future query. |

## Generated SQL comparison

Representative fragments from the provider, with result columns abbreviated. The contract remains skip (default 0) and take (default 50, range 1–500). Negative skip and invalid take return 400. No public cursor, page number or new endpoint filters.

Before, for skip 5 and take 2:

```sql
SELECT [b].[Id], /* remaining mapped columns */ [b].[TimestampUtc]
FROM [BelPaperSignals] AS [b]
ORDER BY [b].[TimestampUtc] DESC, [b].[Id] DESC
OFFSET @__p_0 ROWS FETCH NEXT @__p_1 ROWS ONLY
```

After, with int lower bound 5 and bigint upper bound 7:

```sql
SELECT [n].[Id], /* remaining mapped columns */ [n].[TimestampUtc]
FROM (
    SELECT s.*
    FROM [BelPaperSignals] AS s
    INNER JOIN (
        SELECT [Id], ROW_NUMBER() OVER (ORDER BY [TimestampUtc] DESC, [Id] DESC) AS rn
        FROM [BelPaperSignals] AS keysOnly
    ) AS ranked ON ranked.[Id] = s.[Id]
    WHERE ranked.rn > @p0 AND ranked.rn <= @p1
) AS [n]
ORDER BY [n].[TimestampUtc] DESC, [n].[Id] DESC
```

The first page emits SELECT TOP(@__p_0) and latest emits SELECT TOP(1), both with the same descending timestamp and ID order. EF binds both rank limits via FromSqlInterpolated. The upper bound is calculated in 64-bit arithmetic. No user-supplied identifier or SQL fragment. The database ranks keys, joins selected rows and sorts the result. Deep pages may still require a scan or sort. A unique tie-breaker guarantees repeatability over unchanged data, not a consistent snapshot across concurrent inserts. Async reads retain cancellation tokens.

## Migration review

Compared the [checked-in script](AddBelPaperSignals.sql), migration Up, designer, DbContext and snapshot. All six batches passed [SET PARSEONLY](https://learn.microsoft.com/en-us/sql/t-sql/statements/set-parseonly-transact-sql?view=sql-server-ver17) on this engine. A SELECT probe returned no result under parser-only mode. Parsing checks grammar without compiling or executing. No transactional DDL, index build, history insert or permission check took place.

| Definition | Review |
|---|---|
| Table and PK | 19 columns. Id uniqueidentifier, required primary key, assigned by application. Symbol nvarchar(16), ModelVersion nvarchar(64), SignalType nvarchar(32), Status nvarchar(16) required. |
| Time | TimestampUtc and RecordedUtc required datetimeoffset. EntryUtc and FinishedUtc nullable datetimeoffset. Application must preserve UTC. |
| Numeric | EntryPrice decimal(20,8) nullable. MaxAdverse and MaxFavorable decimal(20,12) required. Revision int required for optimistic concurrency. |
| Payloads | Inputs nvarchar(max) required. Reason, After3, After5, After10 nullable nvarchar(max). No SQL JSON engine needed. No server default constraints or foreign keys. Application supplies initial values. |
| Indexes | Nonunique FinishedUtc + TimestampUtc for settlement. Unique TimestampUtc + Symbol + ModelVersion + SignalType for deduplication. No large JSON column in an index key. |
| History | Forward script wraps DDL and one history entry for 20261226125046_AddBelPaperSignals, EF 8.0.22, in a transaction with client GO separators. Non-idempotent. No destructive forward operation. Down drops the new table and must not be used as a data-preserving rollback. |

No migration file changed. A real rehearsal on an authorized isolated copy is still needed to demonstrate creation, JSON conversion, numeric round trips, revision conflicts, defaults, index uniqueness and recovery.

## Verification results

- dotnet restore NseMcpApi.slnx succeeded. Release build succeeded with zero warnings/errors. Full test run passed **127/127**, zero skipped with the SQL opt-in set. This includes the 118 existing tests for NIFTY, BEL, prediction persistence, warning rules, paper settlement and abstention. Four SQL integration cases and five offline cases were added. Build artifacts were isolated under the temporary directory to preserve tracked outputs. Package vulnerability auditing was disabled for this restore. No security scan result is implied.
- Both Database.HasPendingModelChanges() and dotnet ef migrations has-pending-model-changes reported a matching model and migration snapshot.
- Real EF reads exercised BEL and NIFTY minute ranges on 24 December 2026 (five rows each), latest records, an unmatched injection-shaped symbol, NIFTY prediction history, contemporaneous BEL risk exclusion and both collector status stores.
- Real SQL, projected fixture only. The interceptor replaced only the missing table reference with a read-only projection of six existing BEL candle times and two distinct IDs per time. The database performed ranking, ordering and paging. Expected page sizes 5, 5, 2 and 0 passed, including a timestamp tie spanning pages, repeated reads, latest ID and int.MaxValue skip. The fixture supplied illustrative JSON, six wins and six losses, precision 0.5, median zero, 12 completed observations and six distinct minutes. These are test assertions, not trading performance.
- Unsubstituted SQL emitted error 208 for first and later signals pages, latest and both aggregate reads. Actual loopback HTTP requests to the Release API, pinned to the audited database with collectors and journal worker disabled, produced the following results. The temporary API was stopped.

| GET under /api/paper-trading/bel | HTTP | Body |
|---|---:|---|
| signals | 503 | Paper journal unavailable. Check database and migration. |
| signals?skip=5&take=2 | 503 | Paper journal unavailable. Check database and migration. |
| signals/latest | 503 | Paper journal unavailable. Check database and migration. |
| performance | 503 | Paper journal unavailable. Check database and migration. |
| coverage | 503 | Paper journal unavailable. Check database and migration. |
| signals?take=0 | 400 | Invalid pagination (status checked) |

No successful HTTP response backed by a physical journal has been demonstrated. These 503s are expected until the table exists. A positive real-table test for every route, including empty, populated, duplicate and restart cases, belongs to Phase 2B.

## Repeat the tests

From the .NET solution directory use an authorized local SQL instance with Windows authentication and the same NiftyMarketData fixture dates. The opt-in variable holds an instance name only. Without it the four real SQL tests are skipped. These tests do not create a database or insert fixtures.

```powershell
$env:BEL_READONLY_SQL_INSTANCE = 'DESKTOP-8IQS2SO\SQLEXPRESS123'
$out = Join-Path $env:TEMP 'bel-v2-audit-2a-20261226'
dotnet restore NseMcpApi.slnx "-p:ArtifactsPath=$out"
dotnet build NseMcpApi.slnx -c Release --no-restore "-p:ArtifactsPath=$out"
dotnet test NseMcpApi.slnx -c Release --no-build "-p:ArtifactsPath=$out"
```

## Changed files and handoff

- backend/NiftyPrediction.Infrastructure/BelPaperJournal.cs
- backend/NiftyPrediction.Application/BelPaperMetrics.cs
- nifty/Controllers/BelPaperController.cs
- backend/NiftyPrediction.Tests/BelSqlCompatibilityTests.cs
- This report, [upgrade recommendation](BEL_V2_SQL_Server_Upgrade_Recommendation.md), [roadmap](BEL_V2_Development_Roadmap.md) and [tracker](BEL_V2_Implementation_Progress.md).

Phase 2B can be reviewed for a separately authorized isolated rehearsal. A main database migration still requires a recoverable backup, target and history recheck, rehearsal evidence and explicit approval. No live readiness, trading authorization or SQL support guarantee follows from Phase 2A.
