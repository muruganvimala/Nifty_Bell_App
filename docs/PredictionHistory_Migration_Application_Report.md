# PredictionHistory migration application

## Follow-up verification

SQL Server and EF Core both showed all five migrations applied on `DESKTOP-8IQS2SO\SQLEXPRESS123`, database `NiftyMarketData`. There were zero pending migrations, so this follow-up skipped database update. The original application is documented below. A second review of AddPredictionHistory.sql found no DROP, DELETE, UPDATE or other destructive operation.

The enabled primary key and unique three-column index matched the migration. Fresh hashes for all 2,254 candles, both collector status tables and the original four migration records matched the pre-migration snapshots.

The .NET API ran locally with both collector switches disabled and was stopped after these read-only requests.

| Request | HTTP | Result |
|---|---:|---|
| GET /api/prediction/nifty/history | 200 | `[]` |
| GET /api/prediction/nifty/accuracy | 200 | Zero predictions. Each of the 5, 15 and 30 minute horizons had zero evaluated, correct and excluded rows, with null accuracy. Sideways threshold was 0.0002. |

The previous migration-related HTTP 503 is resolved. PredictionHistory was empty, so there was no accuracy sample. The SQL client reported a legacy TLS 1.0 warning. No server settings were changed.

The repeat solution build completed with zero warnings and errors. All 79 .NET tests passed with no failures or skips.

## Original application

EF Core applied only `20261226023114_AddPredictionHistory` on SQL Express `DESKTOP-8IQS2SO\SQLEXPRESS123`, database `NiftyMarketData`. The update exited successfully. A separate connection confirmed the committed table and history entry. EF listed five applied migrations and zero pending afterward.

## Preflight and execution

The API User Secret matched the intended target. The process supplied that setting explicitly to the design-time factory and verified the actual server and online database. Both collector flags were disabled. SQL and EF agreed on four applied migrations before execution.

1. `20261224170400_InitialMarketSchema`
2. `20261225003732_AddMarketCollectionStatuses`
3. `20261225004253_AddCollectionStatusUpdatedAt`
4. `20261225011613_AddLiveCollectorStatusAndCandleQuality`

The only pending migration was [AddPredictionHistory](../backend/NiftyPrediction.Infrastructure/Migrations/20261226023114_AddPredictionHistory.cs). Its Up method and the [transactional SQL script](AddPredictionHistory.sql) create the table and unique index, with EF recording the migration. No destructive forward statements were present. The rollback-only Down method drops the new table and was not invoked.

The targeted command ran once. The SQL script was reviewed only.

```powershell
dotnet ef database update 20261226023114_AddPredictionHistory --no-build --project backend/NiftyPrediction.Infrastructure --startup-project nifty --context MarketDataDbContext
```

## Verification

There were four tables before and five after, including EF metadata.

| Table | Before | After | Verification |
|---|---:|---:|---|
| MarketCandles | 2,254 | 2,254 | All columns matched |
| MarketCollectionStatuses | 2 | 2 | All columns matched |
| MarketLiveCollectorStatuses | 1 | 1 | All columns matched |
| __EFMigrationsHistory | 4 | 5 | Original rows matched. Only the new entry was added, version 8.0.22 |
| PredictionHistory | Absent | 0 | Created empty |

SHA-256 digests of ordered XML row snapshots, including null values, matched for each original table after excluding only the new migration entry. The digest of the original table names, object IDs and modification timestamps also matched. The candle digest before and after was `0B9A856CD54555EE229B497401D01443A5156551DEE574AD835FADFD7FEEAF95`.

SQL metadata confirmed 14 columns, with only AsOfUtc nullable. PK_PredictionHistory is enabled on Id (bigint identity). IX_PredictionHistory_Symbol_ModelVersion_InputCandleTimeUtc is enabled, unique and unfiltered on Symbol, ModelVersion and InputCandleTimeUtc in that order. Duplicate protection was verified through metadata without inserting test rows into this database.

## Post-migration checks

- `dotnet build NseMcpApi.slnx` succeeded with zero warnings and errors.
- `dotnet test NseMcpApi.slnx` passed 79 tests, zero failures and zero skips.

No other migration was created or applied. No candle writes, SmartAPI startup, WebSocket collection, broker orders, model changes or dataset changes were performed.
