# SmartAPI historical backfill setup

## Configuration

No credential values are stored in `appsettings.json`. Supply these configuration keys through environment variables or .NET user secrets:

| Key | Required | Description |
|---|---:|---|
| `SmartApi__ApiKey` | yes | SmartAPI app API key |
| `SmartApi__ClientCode` | yes | Angel One client code |
| `SmartApi__Pin` | yes | Account PIN/MPIN required by the login API |
| `SmartApi__Totp` | yes for fresh login | Current authenticator TOTP; update before a fresh daily login |
| `SmartApi__ClientLocalIp` | yes | Machine's local IP for required SmartAPI headers |
| `SmartApi__ClientPublicIp` | yes | Public egress IP for required SmartAPI headers |
| `SmartApi__MacAddress` | yes | Machine MAC address for required SmartAPI headers |
| `SmartApi__BaseUrl` | no | Defaults to `https://apiconnect.angelone.in` |
| `SmartApi__InstrumentMasterUrl` | no | Defaults to Angel One's OpenAPIScripMaster JSON URL |
| `ConnectionStrings__MarketData` | yes | SQL Server connection string |

Example for local development using user secrets (run in the API project directory; enter real values locally and do not commit them):

```powershell
dotnet user-secrets init
dotnet user-secrets set "SmartApi:ApiKey" "<your-api-key>"
dotnet user-secrets set "SmartApi:ClientCode" "<your-client-code>"
dotnet user-secrets set "SmartApi:Pin" "<your-pin>"
dotnet user-secrets set "SmartApi:Totp" "<current-six-digit-totp>"
dotnet user-secrets set "SmartApi:ClientLocalIp" "<local-ip>"
dotnet user-secrets set "SmartApi:ClientPublicIp" "<public-ip>"
dotnet user-secrets set "SmartApi:MacAddress" "<mac-address>"
dotnet user-secrets set "ConnectionStrings:MarketData" "<sql-server-connection-string>"
```

The service keeps JWT, refresh, and feed tokens in process memory only. It refreshes JWT tokens when they are near their JWT `exp` time, and logs in with the configured PIN/current TOTP when a usable refresh token is unavailable. No token or credential is written to logs or database. Refresh can work after TOTP expires; a new login requires a current TOTP. The documented SmartAPI login uses client code, PIN, and TOTP; generateTokens uses the refresh token and an Authorization bearer token.

## Migration

The migration is generated but is **not applied automatically**. Review it, configure `ConnectionStrings:MarketData`, back up/confirm the target database, then apply explicitly from the repository root:

```powershell
dotnet ef database update --project backend/NiftyPrediction.Infrastructure/NiftyPrediction.Infrastructure.csproj --startup-project nifty/NseMcpApi.csproj
```

This adds `MarketCollectionStatuses` for durable backfill progress. It reuses the existing `MarketCandles` table and does not create another candle table.

## API examples

Submit one interval/range (the request is awaited until completion or failure):

```http
POST /api/market/collector/backfill
Content-Type: application/json

{
  "symbol": "NIFTY",
  "interval": "1m",
  "fromDate": "2024-12-25",
  "toDate": "2026-12-24"
}
```

For 5-minute candles, use `"interval": "5m"`. The API also accepts `ONE_MINUTE` and `FIVE_MINUTE`. Date ranges are limited to 801 calendar dates per request and split into chunks no larger than 30 days for 1-minute or 100 days for 5-minute data. The collector sends each chunk from 09:15 through 15:30 Asia/Kolkata. Weekends/holidays or unavailable provider history can return empty chunks; those are recorded as processed with zero inserts. It never synthesizes candles.

Check the most recent collector status:

```http
GET /api/market/collector/status
```

The response contains status, symbol, interval, requested range, processed range, inserted candles, skipped duplicates, failed requests, and last successful candle update. A failed or cancelled range can be submitted again; completed date chunks are skipped, while the unprocessed chunk is retried. Candle writes remain unique and idempotent if the database and status checkpoint disagree.

Backfill is sequential and capped to the current published historical request limits: 2 requests/second, 40/minute, 2,000/hour. Transient transport/server/rate-limit responses receive exponential retries, capped at three requests per chunk. The deployed account's entitlements and data availability remain provider-dependent.

## Instrument token verification

The collector downloads the configured instrument master for each backfill and requires exactly one row matching NSE, `AMXIDX`, name `NIFTY`, symbol `Nifty 50`. The official file was checked on 2026-12-25 and its matching row had token `99926000`. The token is resolved dynamically and is not hardcoded.

## Sources

- [Angel One SmartAPI authentication and token documentation](https://smartapi.angelone.in/docs/ResponseStructure)
- [Angel One SmartAPI historical candle documentation](https://smartapi.angelone.in/docs/Historical)
- [Angel One instrument master](https://margincalculator.angelbroking.com/OpenAPI_File/files/OpenAPIScripMaster.json)
