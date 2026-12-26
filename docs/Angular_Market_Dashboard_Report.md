# Angular market dashboard

## Opening the workspace

The existing Angular 20 standalone app lives in `D:\Personal\Project_tut\NiftyLightGBM_App\app\frontend`. Its default route now opens the market dashboard. The previous synthetic dashboard moved to /demo. The other original mock pages still use the legacy API on port 5180. The dashboard has a separate market data service and does not use mock values. ApexCharts was absent. The new charts use Angular SVG and the transport uses @microsoft/signalr 8.

Run these commands in separate PowerShell terminals for historical browsing. Leave the existing Development SQL User Secret in place.

~~~powershell
Set-Location D:\Project\nifty\nifty
$env:DOTNET_ENVIRONMENT='Development'
$env:ASPNETCORE_ENVIRONMENT='Development'
dotnet run --project nifty/NseMcpApi.csproj --no-launch-profile -- --urls http://127.0.0.1:5193 --SmartApi:HostedCollectorEnabled=false --Bel:LiveEnabled=false
~~~

~~~powershell
Set-Location D:\Personal\Project_tut\NiftyLightGBM_App\app\frontend
npm.cmd ci
npm.cmd start -- --host 127.0.0.1 --port 4200
~~~

Open [the dashboard](http://127.0.0.1:4200/). Select 24 December 2026 and 14:00 IST to inspect the saved BEL prediction and corresponding pressure. The selected time denotes completion. A bar labeled 13:55 starts at that time. The production host needs same-origin forwarding for /api/market, /api/prediction and /hubs including WebSocket upgrades. Dev proxy rules are in proxy.conf.json.

## Reading the screen

- HISTORICAL starts on the newest stored candle date. Pick a trading date and five-minute cutoff. Model results show their input time independently of current price. The NIFTY accuracy summary covers up to 500 saved predictions across sessions, including dates after a selected historical cutoff.
- REPLAY steps through stored bars and reveals saved predictions by input candle completion. It hides aggregate accuracy and disables new model runs. This simulates the candle sequence, not the original delivery time of each saved prediction.
- LIVE listens for finalized candles. A fresh one-minute close takes precedence over the five-minute close. Prices represent completed bars, not tick quotes. The UI cannot start a collector. Historical-only or stale five-minute data is excluded in LIVE. A 30-second refresh supplements events.
- DATA UNAVAILABLE indicates missing inputs, results or an unreachable API. No fallback prediction is generated. NO_TRADE appears for false trade-candidate status. Pressure is descriptive and cannot identify actual participants. The BEL models remain experimental.
- Hover or tap bars for OHLC and use chart legend controls to show or hide overlays. Gaps remain empty. EMA 9/20 and prior ten-bar support and resistance use the continuous prefix. Session VWAP requires measured volume with a positive cumulative denominator. NIFTY zero-volume sessions omit the line. Gold diamonds denote Strong or Extreme pressure. Pink triangles denote saved fall scores of at least 0.5.
- Run & save prediction is an explicit POST that may write PredictionHistory using the existing prediction services. NIFTY requires the V1 inference adapter on port 8000 and a valid 13:25–15:25 IST cutoff. BEL requires the separate adapter on port 8188. Browsing, replay and Check pressure require no Python inference.

## Data and integration

The dashboard uses GET /api/market/candles and /latest, GET /api/prediction/nifty/history and /accuracy, POST /api/prediction/nifty, POST /api/prediction/bel/intraday and POST /api/prediction/bel/pressure. Two additional read-only GETs accept tradingDate. /api/prediction/bel/history decodes the existing direction and risk rows for each candle. /api/prediction/bel/pressure computes a session of pressure markers from validated prefixes. No migration is needed.

The client joins SubscribeNifty and SubscribeBel at /hubs/market and rejoins after reconnect. CandleFinalized and PredictionCompleted refresh persisted data. BelPressureUpdated supplies pressure for the matching candle. CollectorStatusChanged displays the reported connection state independently of SignalR availability. The BEL persistence worker now publishes completed BEL candles and valid pressure outside the socket receive loop. Delayed context bars may initially yield partial context. Refresh recomputes the series.

## Files

- Angular added market.ts, market-feed.service.ts, market-chart.component.ts, market-dashboard.component.ts, its HTML and CSS and market-dashboard.spec.ts in src/app.
- Angular updated app.routes.ts, app.component.ts, src/styles.css, proxy.conf.json and npm package and lock files.
- .NET updated BelPredictionController.cs, BelPressure.cs, BelPrediction.cs, BelLiveCollector.cs, MarketHub.cs and Program.cs. No model or schema changes.

## Verification on 26 December 2026

| Check | Result |
|---|---|
| npm.cmd run build | Passed, production initial 328.02 kB, lazy market chunk 88.10 kB |
| npm.cmd test | Passed 18 of 18 in five files using Angular TestBed and Vitest |
| dotnet test NseMcpApi.slnx | Passed 96 of 96 |
| HTTP through Angular proxy | Dashboard, latest candle, BEL history and pressure, NIFTY history and accuracy returned 200 |
| SignalR | Connected using the JavaScript client via port 4200 and joined both groups |
| 24 December historical data | 75 five-minute candles for each instrument, 54 pressure readings and one saved BEL forecast |
| 14:00 IST pressure POST | AbnormalSellingPressure, trade candidate false |

The NIFTY history endpoint returned an empty list. NIFTY probability and hash display was exercised with a test fixture. No new predictions were requested from real models during verification. No SmartAPI collection or orders were started. The browser and native UI bridges were unavailable for screenshot inspection. Angular DOM tests verified both SVG charts, NO_TRADE, replay filtering and missing live data. Check desktop and mobile layout in a browser and verify actual event delivery and freshness during an enabled trading session before treating live mode as validated.
