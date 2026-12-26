# SmartAPI live collector

## Runtime configuration

The collector is opt-in. Keep `SmartApi:LiveCollectorEnabled` false until the database migrations and Angel One credentials are configured. Use environment variables or .NET user secrets:

```powershell
dotnet user-secrets set "SmartApi:LiveCollectorEnabled" "true"
dotnet user-secrets set "SmartApi:WebSocketUrl" "wss://smartapisocket.angelone.in/smart-stream"
dotnet user-secrets set "SmartApi:LiveCandleChannelCapacity" "2048"
dotnet user-secrets set "SmartApi:ReconnectMaximumDelaySeconds" "60"
```

These are the only new live-collector settings. API key, client code, PIN, TOTP, feed-token lifecycle, IP headers, and SQL connection use the Phase 2 configuration in [SmartApiHistoricalBackfill.md](SmartApiHistoricalBackfill.md). The session provider refreshes JWT/feed tokens before the collector opens the socket. The WebSocket carries the JWT, API key, client code, and feed token in the documented headers. The URL must use `wss`; certificate validation remains enabled by .NET defaults.

## SignalR

Hub: `/hubs/market`

Clients call `SubscribeNifty` after connecting. The hub publishes:

- `CandleFinalized`: only after a finalized candle is persisted; includes interval, UTC start/end, OHLC, nullable volume, data quality, and observed tick count.
- `CollectorStatusChanged`: status snapshot, sent every five seconds.

Individual ticks are not broadcast. `GET /api/market/collector/status` includes WebSocket state, last successful tick, last finalized 1-minute and 5-minute candle times, reconnection count, processing errors, missing-data flag, and the latest backfill status fields.

## Processing and persistence

The collector subscribes in V2 LTP mode (mode 1), NSE cash exchange type 1, using the token resolved from the official instrument master. The documented binary LTP packet has a 25-byte token field, int64 sequence number, epoch-millisecond exchange timestamp, and paise price; the processor converts price by dividing by 100. No tick volume is provided in LTP mode, so every live index candle has `Volume = null`.

Ticks are validated, deduplicated by token/sequence/timestamp, and kept in time order within their minute. A two-second late-arrival grace period is used before a minute is finalized. Late ticks after finalization are rejected and recorded as a data gap. No missing candles are synthesized. Five-minute bars are emitted only when all five finalized 1-minute bars exist and the bucket has reached its closing boundary.

The receive loop never waits on SQL. It writes finalized candles to a bounded in-memory channel. A background persistence loop batches available candles, uses the existing repository and unique key, and retries failed database writes while retaining the batch. Shutdown closes the socket, stops aggregation, and drains the buffer for up to 30 seconds. A prolonged database outage or a full buffer is reported as a processing/missing-data issue; memory buffering is not durable across process termination.

Session checks use Asia/Kolkata, Monday through Friday, 09:15 inclusive to 15:30 exclusive. No holiday calendar exists in this repository, so weekday exchange holidays are not currently filtered. The collector marks gaps; it does not automatically backfill them.

## Schema

The generated migration adds `CandleDataQuality` and `ObservedTickCount` to the existing `MarketCandles` table and creates `MarketLiveCollectorStatuses`. It does not create another candle table. Migrations remain manual; review and apply them using the `dotnet ef database update` command in Phase 2 documentation.

## Verification boundary

Unit tests use synthetic binary frames and mocked HTTP/WebSocket abstractions. They do not use SmartAPI credentials. No live authenticated socket test has been run, so account access, actual tick cadence, heartbeat compatibility, and provider availability remain unverified. The API backfill and collector status paths still rely on database migrations being applied before runtime use.

## SmartAPI protocol sources checked 2026-12-25

- [Official SmartAPI WebSocket V2 documentation](https://smartapi.angelone.in/docs/WebSocket2)
- [Official SmartAPI response structure](https://smartapi.angelone.in/docs/ResponseStructure)
- [Official SmartAPI instruments documentation](https://smartapi.angelone.in/docs/Instruments)
