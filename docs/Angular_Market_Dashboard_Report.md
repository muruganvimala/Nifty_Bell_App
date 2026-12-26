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

- HISTORICAL starts on the newest stored five-minute candle date. Pick a trading date, interval and cutoff. Model results show their input time independently of current price. The NIFTY accuracy summary covers up to 500 saved predictions across sessions, including dates after a selected historical cutoff.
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

## Interval selector and verification

The browser connects to the Angular server on 4200. Its proxy forwards market API and SignalR traffic to NseMcpApi on 5193. The API reads NiftyMarketData on SQL Express using the existing Development configuration. Only those services and SQL Server are needed for historical charts, saved predictions, pressure and replay. Run npm.cmd ci once on a fresh checkout, then use the start commands above. No SmartAPI connection is required for historical browsing.

Choose **1 Minute** or **5 Minutes** in the shared Interval dropdown. Both cards default to 5 Minutes. Each request uses the selected symbol, interval and UTC session bounds. The HTTP query accepts OneMinute and FiveMinute as well as the original FiveMinutes and numeric values. The API controller maps these names to the existing domain enum. No model, prediction scheduler or database schema changes were made.

The charts recalculate candle count, IST start time, OHLC, volume, session VWAP, EMA 9 and EMA 20 and prior ten-bar levels at the selected resolution. Scroll horizontally for the full minute chart. A loading request disables interval changes. A failed candle request displays a retry message for that instrument. A successful empty response displays a separate empty state.

Replay tracks elapsed minutes from 09:15 IST. Switching interval preserves the date, mode and cutoff even between five-minute boundaries. At 14:03 the latest eligible one-minute start is 14:02 and the latest eligible five-minute start is 13:55. Live CandleFinalized events merge by symbol and UTC start only for the selected interval. Reloaded rows cannot duplicate those events.

In one-minute view, “Prediction uses the 5-minute model” identifies saved five-minute results. Prediction and pressure POST actions are disabled in this view. BEL pressure and trap details show the last completed five-minute reading separately. Five-minute chart markers are hidden on the minute chart. Both views exclude model inputs that have not completed by the cutoff.

Changed market.ts, market-feed.service.ts, market-dashboard.component.ts, its HTML and CSS, market-chart.component.ts and MarketCandlesController.cs. Added market-interval.spec.ts.

| Interval verification | Result |
|---|---|
| npm.cmd test | 25 passed in six files, including seven interval tests |
| npm.cmd run build | Passed, initial 328.22 kB and dashboard chunk 92.49 kB |
| dotnet build NseMcpApi.slnx | Passed with zero warnings and errors |
| dotnet test NseMcpApi.slnx | 96 passed |
| 24 December 2026 via port 4200, OneMinute | HTTP 200 for both symbols, 375 rows each, last start 15:29 IST |
| Same date, FiveMinute | HTTP 200 for both symbols, 75 rows each, last start 15:25 IST |
| Compatibility | FiveMinutes and 5 also returned HTTP 200 for both symbols |

SignalR event handling was tested using simulated finalized messages with duplicates and future timestamps. Historical HTTP checks used SQL data. No live market session was run. The chart change was tested in Angular's DOM environment.

## Original dashboard verification on 26 December 2026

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
