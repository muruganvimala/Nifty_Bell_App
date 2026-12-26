# NIFTY Prediction System Architecture Audit

Audit date: 2026-12-24  
Repository root: `D:\Project\nifty\nifty`

## Executive summary

The repository is currently a small ASP.NET Core .NET 8 API that connects to the NSE MCP endpoint and exposes tool listing and an index-history route. The solution builds successfully with `dotnet build NseMcpApi.slnx --no-restore` (0 warnings, 0 errors). There is no evidence in this repository of the proposed NIFTY 50 prediction platform beyond that NSE MCP slice. In particular, Angel One SmartAPI collection, candle processing, persistence, ML, Angular, SignalR, authentication, automated tests, and deployment are absent.

No live NSE MCP call was made. Endpoint behavior, tool availability, credentials, and live data are therefore **NEEDS_VERIFICATION**. The current SmartAPI documentation supports `ONE_MINUTE` and `FIVE_MINUTE`; its published historical limits are 30 days/request for 1-minute and 100 days/request for 5-minute, and its current rate table lists 2 requests/second, 40/minute, and 2,000/hour for getCandleData. These are documented limits, not a guarantee of account access or service availability. [Angel One Historical API documentation](https://smartapi.angelbroking.com/docs/Historical)

## Repository inventory

| Area | Evidence | Status | Priority |
|---|---|---:|---:|
| API / hosting | `nifty/NseMcpApi.csproj`, `nifty/Program.cs`, .NET 8 Web SDK | IMPLEMENTED (basic) | High |
| NSE MCP | `nifty/NseMcpClient.cs` | PARTIAL | High |
| NSE history route | `nifty/Controllers/NiftyController.cs` | PARTIAL | High |
| Domain / Application / Infrastructure projects | No project/files found | MISSING | High |
| EF Core / SQL Server / DbContext | No packages, config, or code found | MISSING | Critical |
| SmartAPI client/auth | No files/packages/config found | MISSING | Critical |
| Historical 1m/5m collection | No implementation found | MISSING | Critical |
| Live WebSocket collection | No implementation found | MISSING | Critical |
| 1m/5m aggregation and quality checks | No implementation found | MISSING | Critical |
| Python / LightGBM / model registry | No Python files or artifacts found | MISSING | Critical |
| Angular dashboard | No package manifest or frontend files found | MISSING | High |
| SignalR | No hub or registration found | MISSING | High |
| Authentication / authorization | `UseAuthorization()` only; no authentication scheme or policies | PARTIAL | High |
| Logging / exceptions | Default ASP.NET logging only; no exception middleware or structured domain logging | PARTIAL | Medium |
| Tests | No test project or test files found | MISSING | High |
| Deployment/configuration | appsettings and launch settings only; no container/CI/deployment manifests | PARTIAL | Medium |
| Build | .NET solution build succeeded locally | IMPLEMENTED | Medium |
| Git metadata | No `.git` repository detected at workspace root | NEEDS_VERIFICATION | Low |

## Current architecture diagram

```mermaid
flowchart LR
    Caller[HTTP caller] --> API[ASP.NET Core .NET 8 API]
    API --> Controller[NiftyController]
    Controller --> Client[NseMcpClient]
    Client --> NSE[NSE MCP endpoint]
```

The current API has a direct controller-to-NSE-client dependency. There are no application/domain boundaries, persistence, background collection, or frontend connections.

## Target architecture diagram

```mermaid
flowchart LR
    subgraph UI[Angular dashboard]
      Dashboard[Charts, status, predictions]
    end
    subgraph Backend[ASP.NET Core .NET 8 / Clean Architecture]
      API[HTTP API + auth]
      Hub[SignalR hub]
      App[Application use cases]
      Domain[Domain models and rules]
      Infra[Infrastructure adapters]
      Collect[Hosted collectors]
      Agg[1m / 5m aggregation]
      DB[(SQL Server / EF Core)]
    end
    subgraph Providers[External providers]
      Smart[Angel One SmartAPI REST + WebSocket]
      NSE[NSE MCP]
    end
    subgraph ML[Python ML engine]
      Feature[Feature engineering]
      Train[LightGBM training/evaluation]
      Infer[Inference]
      Registry[Model registry/artifacts]
    end
    Dashboard --> API
    Dashboard <--> Hub
    API --> App
    App --> Domain
    App --> Infra
    Infra --> DB
    Collect --> Smart
    Collect --> Agg
    Agg --> Infra
    API --> NSE
    App <--> Infer
    Infer --> Feature
    Train --> Feature
    Train --> Registry
    Infer --> Registry
```

## Component findings

### API and NSE MCP integration

- **Component:** ASP.NET Core API. **Files:** `nifty/Program.cs`, `nifty/NseMcpApi.csproj`. **Status:** PARTIAL; basic hosting and controller mapping exist. `AddHttpClient<NseMcpClient>` sets a 60-second timeout. No Swagger/OpenAPI, health endpoints, authentication setup, global exception handling, or application service layer is present. **Required:** add use-case services/DTOs, validation, API documentation, health checks, and consistent error responses. **Dependencies:** ASP.NET Core. **Priority:** High.
- **Component:** NSE MCP client. **File:** `nifty/NseMcpClient.cs`. **Status:** PARTIAL. It performs initialize, initialized notification, tools/list, and `get_index_history` calls with JSON-RPC and basic SSE extraction; requests are serialized through a semaphore. The URL and protocol version are hardcoded. It does not expose typed MCP results, protect session state against server/session lifecycle changes, or provide an explicit health/capability policy. **Required:** move endpoint/protocol settings to validated configuration, improve protocol error/timeout diagnostics, and test using HTTP handler fakes. Preserve this integration. **Dependencies:** HttpClient, System.Text.Json. **Priority:** High.
- **Component:** NSE history route. **File:** `nifty/Controllers/NiftyController.cs`. **Status:** PARTIAL. It requests two 12-month windows, parses embedded text JSON, combines by date, and returns the result. Hardcoded as-of date (`2026-12-24`), index string, and pagination assumptions make it non-operational over time; response parsing can throw for missing/empty fields; `combined.First()`/`Last()` fails on empty data; errors are not mapped to stable API responses. **Required:** date input/clock policy, robust typed parsing and validation, configurable index, proper errors, and API contract tests. **Priority:** High.

### Market data and candle processing

- **SmartAPI client/authentication:** **MISSING.** No Angel One code/config exists. Implement secure token lifecycle and typed REST/WebSocket adapters only after confirming account/token prerequisites. **Priority:** Critical.
- **Historical collection:** **MISSING.** No backfill orchestration, resumable chunk state, or persistence exists. Current SmartAPI docs list `ONE_MINUTE` and `FIVE_MINUTE`; max request spans are 30 and 100 days respectively. Current official table lists getCandleData at 2/s, 40/min, 2,000/hour. A conservative limiter and exact chunking should obey all caps; account-side restrictions remain NEEDS_VERIFICATION. **Priority:** Critical.
- **Live collector/WebSocket:** **MISSING.** No WebSocket, heartbeat, subscription management, reconnect policy, or token redaction exists. SmartAPI docs describe WebSocket Streaming 2.0 and up to three concurrent connections per client code. Confirm current payload/heartbeat semantics when implementing. **Priority:** Critical.
- **1m/5m aggregation:** **MISSING.** No tick model or aggregation code exists. Implement idempotent tick handling, out-of-order policy, exchange-local interval boundaries, volume semantics, candle finalization, session checks, and gap/quality tracking. NSE regular session convention is Asia/Kolkata; confirm holiday/session calendar source before production. **Priority:** Critical.

### Database and persistence

- **SQL Server / EF Core:** **MISSING.** No EF Core/SqlClient packages, DbContext, migrations, connection configuration, or SQL schema exists. Thus there are no existing tables to preserve or duplicate. **Required:** define domain-owned candle/status/quality/prediction/model entities; map UTC timestamps, decimal precision, nullable volume, uniqueness, and useful indexes; add migration only after schema review. **Dependencies:** EF Core SQL Server. **Priority:** Critical.
- **Expected entity review:** No current equivalents found for MarketCandle, optional MarketTick, MarketCollectionStatus, MarketDataQuality, PredictionHistory, or ModelRegistry. Prefer candle uniqueness on instrument + interval + UTC bucket and idempotent upsert behavior. **Priority:** Critical.

### ML engine

- **Python/LightGBM:** **MISSING.** No Python source, requirements, model files, feature definitions, or training pipeline exists. The claimed production model and 75 features cannot be confirmed from this repository. No artifact should be overwritten or retrained. **Required:** establish data contracts and reproducible training/evaluation/inference interfaces; preserve an existing pipeline if separately located and supplied. Validate temporal splits, timestamp alignment, label horizon, leakage, and out-of-sample results before deployment. **Priority:** Critical.
- **UP/DOWN/SIDEWAYS, 1m/5m features:** **NEEDS_VERIFICATION.** No model or feature code is present. **Priority:** Critical.

### Frontend and real-time updates

- **Angular dashboard:** **MISSING.** No Angular workspace or package manifest found. **Required:** add dashboard using a supported version selected at implementation time; chart/history, interval selection, live updates, collector/backfill state, predictions and API integration. **Priority:** High.
- **SignalR:** **MISSING.** No hub, client package, or registration. **Required:** publish finalized candles and status updates with bounded fan-out and authorization. **Priority:** High.

### Security, operations, and tests

- **Authentication/authorization:** **PARTIAL.** Authorization middleware is registered but no authentication handler is configured, no `UseAuthentication()` exists, and no endpoint policy is applied. All current controller routes are effectively anonymous. **Required:** define identity/auth scheme and route policies before exposing operational controls. **Priority:** High.
- **Secrets:** No SmartAPI secrets exist in files. `appsettings*.json` contain only logging/host settings. Credential storage cannot yet be assessed beyond absence; use secret store/environment injection and never log JWT/feed tokens. **Status:** NEEDS_VERIFICATION. **Priority:** Critical.
- **TLS/logging/reliability:** No custom TLS override exists in the observed code. HttpClient defaults are used. No structured collector logging, retry, circuit breaking, or shutdown-managed hosted services exist. **Status:** PARTIAL/MISSING. **Priority:** High.
- **Tests:** No tests exist. Add deterministic unit tests for parsing, aggregation, bucketing, and idempotency, plus integration tests with fake HTTP/WebSocket boundaries. Never require live trading credentials. **Priority:** High.
- **Deployment:** No CI, container, or deployment files found. **Status:** MISSING. **Priority:** Medium.

## Data flow review

Current flow: HTTP request -> `NiftyController` -> `NseMcpClient` -> NSE MCP -> embedded JSON text -> controller combines and returns JSON. No database or cache is involved.

Target flow: historical REST chunks and live WebSocket ticks -> validated normalized market events -> 1-minute candle upsert/finalization -> 5-minute rollup -> SQL persistence and quality/status tracking -> feature/inference interface -> prediction history -> API and SignalR -> Angular dashboard. Every boundary needs explicit timezone and instrument identity contracts. Data must remain tagged as provider-sourced; no fabricated candles should fill gaps.

## Database design review

No schema exists to review. For the eventual design, use UTC `datetimeoffset` or an explicitly defined UTC `datetime2` convention; store exchange-local session date/bucket identity separately where useful. Use decimal precision appropriate for index prices (for example `decimal(18,4)`, validated against provider precision). Represent absent volume as nullable. Add a unique key for `(InstrumentId, Interval, BucketStartUtc)` and indexes for history retrieval and status queries. Use migrations and idempotent writes; avoid creating a separate tick table unless replay/audit needs justify its storage cost.

## API design review

Existing routes are `GET /api/Nifty/history` and `GET /api/Nifty/tools`. Both have cancellation-token parameters. History currently has no query parameters and returns an anonymous shape. There are no historical-candle/latest-candle/status/backfill/collector/prediction/model routes. Operational mutations should be authenticated and constrained; read-only market endpoints can have a separate policy. Define typed DTOs, paging/range limits, validation, and stable problem responses.

## ML integration review

No engine or integration contract is present. Do not claim existing 75-feature support. Before exposing prediction results, establish a versioned input schema, exact feature list, interval/timezone alignment, horizon and label definition, missing-data behavior, model metadata/registry, and temporal holdout evaluation. Training and inference should share feature transforms; no future candle or label-derived input may enter features.

## Security review

No credentials are committed in the observed settings, but no authentication or authorization boundary is in place. The current endpoints are anonymous. Add secure secret injection, token redaction, TLS verification, authentication and endpoint policies, request validation and bounded ranges. Retry only idempotent reads and use durable chunk checkpoints to resume backfills without duplicate rows. Ensure hosted collectors honor cancellation and close sockets during shutdown.

## Implementation roadmap

1. Preserve and harden the current NSE MCP adapter and history endpoint; add typed contracts, configuration, error handling, and tests.
2. Add Clean Architecture projects and core domain contracts, SQL Server/EF Core schema, migrations, and persistence tests.
3. Implement SmartAPI authentication/client and historical chunk collection with documented interval spans and conservative rate limiting.
4. Implement live feed lifecycle, validated 1-minute candles, 5-minute aligned aggregation, status, and data-quality observability.
5. Establish Python ML contracts and pipeline only if/when the source model/data pipeline is available; do not fabricate existing 75-feature/model state.
6. Add secured API endpoints and SignalR events, then Angular dashboard integration.
7. Add deployment/operations configuration and run relevant .NET, Python, and frontend checks.

## Verification limitations

- No live NSE MCP or SmartAPI call was made; provider behavior and data availability are not confirmed.
- No SmartAPI credentials, SQL Server instance, production model artifacts, Python environment, Angular workspace, or tests are present in the repository inventory.
- Official SmartAPI historical interval/range/rate-limit information was checked on 2026-12-24: [Historical API documentation](https://smartapi.angelbroking.com/docs/Historical). Account-specific enforcement, entitlements, and live WebSocket behavior require service-side verification.

## Implementation update (after baseline audit)

This section records repository changes made after the initial inventory above.

### Added

| Component | Files | Result | Status |
|---|---|---|---|
| Clean Architecture projects | `backend/NiftyPrediction.Domain`, `backend/NiftyPrediction.Application`, `backend/NiftyPrediction.Infrastructure` | Layered projects added and referenced by the API | IMPLEMENTED (foundation) |
| Candle domain model | `backend/NiftyPrediction.Domain/MarketCandle.cs`, `MarketTick.cs` | UTC timestamps, supported 1m/5m intervals, interval boundary and OHLC validation, nullable volume | PARTIAL |
| Candle rollup | `backend/NiftyPrediction.Application/CandleAggregation.cs` | Produces a 5m candle only for five contiguous, same-symbol, aligned 1m candles; sums volume only when all volumes are known | PARTIAL |
| Persistence | `backend/NiftyPrediction.Infrastructure/MarketDataDbContext.cs`, `EfMarketCandleRepository.cs` | SQL Server EF mapping, decimal precision, unique symbol/interval/start key, range/latest reads, update-safe upsert behavior | PARTIAL |
| Migration | `backend/NiftyPrediction.Infrastructure/Migrations/*` | Initial `MarketCandles` schema generated; not applied to a database | IMPLEMENTED (not deployed) |
| Candle read API | `nifty/Controllers/MarketCandlesController.cs` | `GET /api/market/candles` and `GET /api/market/candles/latest`; bounded range/interval validation, 503 while DB is unconfigured | PARTIAL |
| Deterministic tests | `backend/NiftyPrediction.Tests/CandleAggregationTests.cs` | Covers OHLCV rollup, missing minute rejection, timestamp alignment | IMPLEMENTED (3 tests) |

The SQL connection is read from `ConnectionStrings:MarketData` (environment override: `ConnectionStrings__MarketData`). No connection string or credential was added. The design-time migration factory uses LocalDB only as a fallback to generate migrations; application startup does not automatically migrate or connect when the setting is absent.

### Verified commands

- `dotnet build NseMcpApi.slnx` — passed, 0 warnings and 0 errors.
- `dotnet test NseMcpApi.slnx` — passed, 3 tests, 0 failed.
- `dotnet ef migrations add InitialMarketSchema ...` — generated the migration successfully. No live SQL Server was available, so migration application and persistence behavior against SQL Server remain NEEDS_VERIFICATION.

### Remaining gaps / limitations

- SmartAPI authentication, historical backfill, WebSocket collector, rate limiter, reconnect/heartbeat, collector status, and tick-to-1m aggregation remain MISSING. The docs support 1m and 5m and publish 30/100-day request windows for those intervals, but no provider integration was exercised.
- No live provider access or credentials were available; no market data was fetched or fabricated.
- `MarketTick` is a domain contract only; provider-specific cumulative versus incremental volume semantics still need to be verified before tick aggregation is implemented.
- SQL persistence API is ready for configured deployments but has no configured database, collector write flow, or applied schema.
- Authentication/authorization, global exception mapping, OpenAPI/Swagger, SignalR, Angular UI, Python/LightGBM feature pipeline, model registry, prediction endpoints, and deployment automation remain MISSING or PARTIAL as described in the baseline findings.
- No production model or 75-feature definition was present; no model artifacts were created or changed.
