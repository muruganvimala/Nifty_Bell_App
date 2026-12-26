# Prediction persistence implementation report

## Scope and database state

Offline work completed December 26, 2026. No SmartAPI or live collection was started. No order, backfill, migration application, retraining or production prediction write occurred. The local HTTP smoke check used both collector switches set to false and the API was stopped afterward. Read-only SQL checks on NiftyMarketData found four applied migrations, no PredictionHistory table, and 2,254 candle rows.

The generated [forward SQL script](AddPredictionHistory.sql) is for review only. It moves from 20261225011613_AddLiveCollectorStatusAndCandleQuality to 20261226023114_AddPredictionHistory. It creates the table, identity primary key, unique index on (Symbol, ModelVersion, InputCandleTimeUtc) and migration history entry. It is a single-use incremental script. Confirm the SQL Express target, current migration and backup before an approved application. The design-time factory falls back to LocalDB without an explicit environment override. The script does not select a database.

Reproduce the script without updating any database from the solution root.

```powershell
dotnet ef migrations script 20261225011613_AddLiveCollectorStatusAndCandleQuality 20261226023114_AddPredictionHistory --project backend/NiftyPrediction.Infrastructure --startup-project nifty --context MarketDataDbContext --output docs/AddPredictionHistory.sql
```

## Behavior

- Successful available POST and automatic V1 predictions record the class, three probabilities, symbol, model version/hash, data quality, volume status, input candle start UTC, actual prediction response time UTC, optional historical cutoff and inference HTTP round-trip milliseconds. Latency excludes candle retrieval, SQL insertion and SignalR delivery. Unavailable or mismatched results are skipped or rejected.
- The first committed result wins across manual, automatic and historical requests sharing a key. EF checks existing rows and handles SQL Server duplicate-key races. A repeated POST may recompute but cannot overwrite history or publish a duplicate. Standalone Python replay bypasses this API and does not write history.
- Only the candle persistence worker submits prediction work, after upsert. The WebSocket receive loop never waits for inference or storage. A nonblocking one-slot channel keeps the latest pending start. A separate scoped worker rejects expired triggers, rechecks SQL history and requires a completed, observed live rollup. Start times 13:20–15:20 IST correspond to eligible closes 13:25–15:25. The worker does not retry failed triggers or replay downtime automatically.
- Subscribe with SubscribeNifty on /hubs/market. PredictionCompleted sends the saved row after insert. SignalR delivery is best effort. Reconnect clients can reconcile through history.
- Nse:Holidays in nifty/appsettings.json contains ISO dates from the [NSE 2026 capital market circular](https://archives.nseindia.com/content/circulars/CMTR71775.pdf). Weekends and listed dates are excluded from regular-session parsing, tick aggregation, prediction, coverage and evaluation. Maintain this list for amendments and new years. Special sessions and standalone Python replay are outside this calendar. The calendar filters eligibility and does not itself open or close a socket.
- Coverage checks persisted five-minute slots from 09:15 to 15:25 IST after the two-second grace. Missing, duplicate, invalid, sparse and unfinished slots require recovery. The monitor reports NonTradingDay, WaitingForClose, Healthy, RecoveryRequired or Recovered. Recovered means an observed gap for that day is now resolved in SQL. This observation is process-local and resets on restart. Existing collector flags retain incident history. No candles are synthesized or repaired automatically.
- Accuracy compares the input close with closes exactly 5, 15 or 30 minutes later. It requires every intervening finalized valid bar in that session. Missing or immature outcomes count as excluded. Accuracy is correct/evaluated or null with no eligible outcomes. The ±0.02% inclusive sideways band matches the V1 TargetGenerator default. Longer horizons are diagnostics. Results pool stored historical and live V1 predictions in the requested page, so they do not establish forward performance.

## HTTP contract

All routes share /api/prediction/nifty.

| Method | Relative path | Behavior |
|---|---|---|
| POST | base | Existing symbol and optional asOfUtc input. Save successful predictions after migration. |
| GET | /latest | Existing on-demand inference, no history write. |
| GET | /history | Stored NIFTY V1 rows ordered by descending input time. Default limit 100. |
| GET | /history/latest | Latest stored by input time. HTTP 204 if empty. |
| GET | /accuracy | Score up to 500 latest predictions by default. |
| GET | /coverage?tradingDate=2026-12-24 | Five-minute coverage and missingOrInvalidUtc. Defaults to today in India. |

History and accuracy accept limit 1–1000 and optional exclusive beforeUtc cursor, using the previous page's last input timestamp. History-dependent requests need the approved migration. Before application, a successful inference POST can return 503 at the storage step.

## Files

Created under backend unless otherwise noted.

- NiftyPrediction.Domain/PredictionHistory.cs
- NiftyPrediction.Application/IPredictionHistoryStore.cs, PredictionSchedule.cs, PredictionEvaluation.cs, NseCalendar.cs, SessionCoverage.cs
- NiftyPrediction.Infrastructure/EfPredictionHistoryStore.cs, PredictionRecorder.cs, AutomaticPredictionService.cs
- NiftyPrediction.Infrastructure/Migrations/20261226023114_AddPredictionHistory.cs and its .Designer.cs
- NiftyPrediction.Tests/PredictionHistoryTests.cs
- nifty/Controllers/PredictionHistoryController.cs
- docs/AddPredictionHistory.sql and this report

Modified files.

- backend/NiftyPrediction.Application/MarketPredictionContracts.cs and LiveCandleAggregation.cs
- backend/NiftyPrediction.Infrastructure/MarketDataDbContext.cs, Migrations/MarketDataDbContextModelSnapshot.cs, PythonMarketPredictionService.cs, SmartApiLiveCollectorService.cs and SmartApiHistoricalCandleClient.cs
- nifty/Program.cs, appsettings.json, Controllers/MarketPredictionController.cs and Hubs/MarketHub.cs

## Verification

- dotnet build NseMcpApi.slnx succeeded with zero warnings and errors.
- dotnet test NseMcpApi.slnx passed 78 tests. After adding the worker integration test the final rebuilt suite passed 79 with zero failed or skipped using dotnet test NseMcpApi.slnx --no-build.
- Python virtual environment, python -m pytest -q --tb=short passed 389 tests and 163 subtests. Original model, ordered schema and five-minute dataset hashes matched the prior baseline.
- New offline tests exercise EF InMemory storage, index metadata, duplicate suppression, publish-once behavior, scheduling, holiday and weekend blocking, coverage recovery, outcome gaps and exact thresholds. The worker test used mocked Python and a test publisher with real application logic. No SQL Server insert race or real SignalR client was tested.
- Local GET coverage returned 200 Healthy with 75 expected slots and no gaps on December 24. December 25 returned 200 NonTradingDay. History, history/latest and accuracy returned 503 with the missing-migration diagnostic. No real accuracy percentages are available yet.
- The SQL client reported legacy TLS 1.0. Review server encryption support separately.

## Monday validation still required

After approval and migration verification, check real SQL inserts, concurrent duplicate protection, history paging and SignalR subscribers. During the next regular market session validate actual authentication, subscription, tick continuity, null volume, five-minute persistence, automatic prediction after 50 contiguous bars, reconnect gaps and recovery. Confirm one stored event per eligible input and compare all three scores as outcomes mature. This report makes no live validation claim.
