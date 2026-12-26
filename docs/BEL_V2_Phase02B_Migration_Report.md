# BEL V2 Phase 2B · Migration report

**Completed 2026-12-26 IST.** Only 20261226125046_AddBelPaperSignals was applied, first on the restored rehearsal database and then on NiftyMarketData. No Phase 3 work, live market collection, broker orders, retraining, compatibility change or SQL upgrade.

[Backup and recovery](BEL_V2_Phase02B_Backup_Recovery.md) · [SQL and HTTP evidence](BEL_V2_Phase02B_SQL_Integration.md) · [Tracker](BEL_V2_Implementation_Progress.md)

## Controls and sequence

1. Confirmed Development User Secrets and any existing database environment override resolve to the intended SQL Express instance and Windows-authenticated catalog. Bound the design-time factory explicitly per process, overriding only the catalog for rehearsal. Confirmed server, DB name and ID, online status, exact version 10.50.4000.0 and compatibility 100. No LocalDB. User tables, indexes, object names, migration IDs and baseline counts agreed with Phase 2A.
2. Release EF migration listing found five applied and exactly one pending. The regenerated forward script matched [the reviewed script](AddBelPaperSignals.sql) after line-ending and outer whitespace normalization. It adds one table, two indexes and one history entry. No destructive forward statements or unrelated migration changes.
3. Created and verified a new backup, restored into NiftyMarketData_BEL2B_20261226_233847_249, verified identity and data digests, then ran EF database update targeting only the approved migration via MarketDataDbContext. Verified real schema, persisted fixtures, evaluation, SQL constraints, all 15 HTTP checks, integrity and the full .NET suite before touching the main schema.
4. Immediately before the main update, repeated checks of database identity and ID, version, compatibility, table count, row counts, journal absence, five digests, EF list and script match. EF reported only the intended migration followed by Done. Repeated physical inspection, CHECKDB, EF list and digests. Both databases now have six migrations and zero pending.
5. Verified empty main HTTP responses with background services disabled. Enabled the paper worker in Development only and verified binding via its unfinished-row SQL poll before any valid endpoint read. Repeated main HTTP checks. All temporary verification APIs were stopped.

## Before and after on NiftyMarketData

| dbo table | Before | After |
|---|---:|---:|
| MarketCandles | 82,228 | 82,228 |
| PredictionHistory | 12 | 12 |
| MarketCollectionStatuses | 2 | 2 |
| MarketLiveCollectorStatuses | 1 | 1 |
| __EFMigrationsHistory | 5 | 6 |
| BelPaperSignals | absent | 0 |

SHA-256 over UTF-8 encoded, key-ordered SQL FOR XML RAW, BINARY BASE64 results, comparing only the original five history rows for the history digest. All matched before and after on both databases.

```text
MarketCandles ECF4F540E7EE8FB0B2950C15F8A6C7A6AA40CD1530372853D09630A529AEDDB8
PredictionHistory D5DB351C82B14DA3C170E80C5E045B40FB88853B82F02010C954E03F18EF5AD8
MarketCollectionStatuses 3A5F3AB54BB952E94313D537FC6089D6F89C96703D300EB26A255E6EE1E0A7AA
MarketLiveCollectorStatuses 169364D5E7968D1B8F3BC585A077BACF6E9246ECF3AA4E1D792B620B11F42D59
__EFMigrationsHistory 37025CDF61A3D06F9DC8FCDF131903CDB8F56FB9A8F30826CC2AA53C282405A8
```

On both targets the history entry has ProductVersion 8.0.22. DBCC CHECKDB WITH NO_INFOMSGS, ALL_ERRORMSGS returned no reported errors. The server version and level remain unchanged. All five original model SHA-256 hashes matched the [Phase 1 baseline](BEL_V2_Architecture_Audit.md) before and after.

## Configuration and validation

Development appsettings now sets Bel:PaperTradingEnabled true, Bel:LiveEnabled false and SmartApi:HostedCollectorEnabled false. The prior settings compared equal after removing those additions. No higher-priority flag overrides were found. The hosted collector switch also keeps the automatic NIFTY prediction worker off. No real trading path was added. NO_TRADE, V1 model files and thresholds are unchanged. The local API must start with the updated build to run the worker. An idle worker does not generate its own market events.

- Restore succeeded with package audit disabled. Release build succeeded with zero warnings and errors. Temporary build output isolated tracked artifacts. Full .NET suite passed 128/128, zero skipped, both before and after main migration with the isolated SQL test enabled. EF reported no model/snapshot difference. No frontend changes, so no Angular run. No Python training or test run.
- Phase-specific changes extend the existing BelPaperJournal.cs and BelPaperController.cs with the optional signalType filter, add backend/NiftyPrediction.Tests/BelPaperRehearsalTests.cs and update nifty/appsettings.Development.json. Other changes are the three Phase 2B documents, roadmap and tracker. Existing pending Phase 2A work was retained.
- Production journal data remains empty. Actual session behavior is unverified. Next work is Phase 3 planning under separate authorization. Keep the legacy engine and TLS risks from the [upgrade assessment](BEL_V2_SQL_Server_Upgrade_Recommendation.md) open.
