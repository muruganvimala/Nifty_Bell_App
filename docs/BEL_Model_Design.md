# BEL intraday module — audit and implementation plan

1. Reuse MarketCandles, its unique symbol/interval/UTC key, EF repository, SmartAPI authentication, chunking, throttling and parsing. SQL initially contained only 1,875 one-minute and 379 five-minute NIFTY rows. Keep NIFTY V1 and the existing collector's LTP subscription separate. Resolve BEL-EQ in NSE cash and context indices dynamically. Collect historical minutes and five-minute bars, with five-minute context. Use a separately enabled quote stream for BEL and context, reject unmeasured volume for inference and never impute it.
2. Build a causal five-minute rules baseline before fitting models. Compute every indicator inside session, align context by exact bar start and exclude incomplete or discontinuous prefixes. Volume is required for BEL. Do not import the original NIFTY feature builder or sentinel.
3. Create labels using only subsequent same-session bars. Compare candidate thresholds on development data, freeze the choice before the final test, split by complete dates and run expanding walk-forward checks. Persist independent, hashed BEL direction and risk artifacts outside V1.
4. Add a separate FastAPI adapter and .NET POST with the existing SQL repository. Keep HTTP inference off the receive loop. Persist both results atomically in PredictionHistory with model type encoded in ModelVersion for the existing unique key. Map binary labels to short storage codes and expose explicit named probabilities on the wire. Use a separate BEL group on MarketHub.
5. Exercise offline fixtures, real historical data where available and both test suites. Keep live collection disabled during this closed-market implementation. Report history coverage, rule results, out-of-sample metrics and limitations. No migrations or broker orders.

## Delivered components

- Application contracts live in BelPrediction.cs. LiveCandleAggregation.cs retains the NIFTY default and only sums known BEL volume increments.
- Infrastructure uses BelUniverse.cs, SmartApiHistoricalCandleClient.cs, BelLiveCollector.cs and BelPredictionService.cs. Program.cs registers services. BelCollectionController.cs and BelPredictionController.cs expose HTTP handlers. MarketHub.cs adds BEL subscriptions. Tests live in BelTests.cs and SmartApiTests.cs.
- In NiftyLightGBM_App the separate modules are src/bel_baseline.py, src/bel_train.py and src/bel_api.py. Tests are in integration_tests/test_bel.py. The models/bel folder contains experimental.csv, baseline.json, evaluation.json, direction.txt and risk.txt. The NIFTY feature list and V1 adapter are independent.

## Collection and quality

POST /api/market/bel/backfill accepts {"fromDate":"2026-07-01","toDate":"2026-12-24"}. This real historical run used NiftyMarketData. Existing timestamps are skipped. The resolver requires NSE BEL-EQ with name BEL and cash type. It rejects ambiguous or nonnumeric tokens. Index context requires NSE AMXIDX. The master exposed NIFTY PSE, a broad public-sector proxy. NIFTY India Defence was unavailable. PSE does not measure the defence sector specifically.

| Series | Interval | Inserted | Existing skipped | Missing versus configured sessions |
|---|---|---:|---:|---:|
| BEL | 1m | 44,310 | 0 | 1,440 |
| BEL | 5m | 8,967 | 0 | 183 |
| NIFTY | 5m | 8,615 | 375 | 160 |
| BANKNIFTY | 5m | 8,987 | 0 | 163 |
| PSE | 5m | 9,095 | 0 | 55 |

Missing counts use the configured trading calendar. Holidays and provider gaps need reconciliation. SQL showed distinct UTC starts, HistoricalValidated quality and non-null volume on every stored BEL bar. Provider zeros are retained. Null, fractional and negative BEL volumes fail historical validation. No NIFTY sentinel is used. The original four NIFTY off-session rows are outside the session filter.

Live collection is opt-in with Bel:LiveEnabled=true and SmartApi:HostedCollectorEnabled=true. Keep both false during offline testing. The [SmartAPI V2 quote layout](https://github.com/marketcalls/openalgo/blob/main/broker/angel/streaming/smartWebSocketV2.py) supplies cumulative day volume in mode 2. The decoder differences successive equity observations. Only a subscription established by session open may use the first opening-minute total. Mid-session startup, resets or missing whole minutes leave an unknown increment and exclude the affected bucket. Index volumes stay null. The existing NIFTY stream takes priority when enabled. A bounded queue separates SQL writes from socket processing. Queue overflow and failed writes are logged and need coverage review. Inference is HTTP-triggered outside this loop.

Confirm actual subscription, auction volume semantics, delayed quotes at minute boundaries, reconnect behavior, live OHLC and volume against finalized provider bars before using live results. Gaps or sparse bars can prevent predictions for the rest of the session. Historical insert-only collection cannot repair an already occupied sparse timestamp. Live trading-day behavior and real SignalR client receipt remain unverified.

## Feature and rule contract

The API uses UTC candle starts with completion at or before the cutoff. Session starts at 09:15 IST and ends at 15:30. It requires a continuous BEL prefix from the open with final Complete or HistoricalValidated bars. Each session resets indicators. Missing index returns remain missing. Context uses the open-to-close return at the same five-minute start. Defence takes priority over PSE if present. Reassess that change in proxy before deploying a new feed.

VWAP is cumulative typical price times shares divided by cumulative shares. EMA spans are 9 and 20. RSI and ATR use exponentially smoothed gains, losses and true ranges with alpha 1/14. Support and resistance use the previous ten lows and highs. Relative volume divides by the previous 20 bars' mean. Default warm-up requires 21 bars and nonzero denominators. No future values enter the 14 ordered inputs listed in evaluation.json.

Set BEL_ followed by the uppercase Rules field in the Python process. Defaults below are fractions except RSI, counts and ratios.

| Setting suffix | Default | Test |
|---|---:|---|
| VWAP_BUFFER | 0 | Close below VWAP by more than the buffer |
| EMA_BUFFER | 0 | EMA9 below EMA20 by more than the buffer |
| RSI | 45 | RSI below threshold |
| RED_ATR | 0.8 | Open minus close exceeds ATR multiple |
| RELATIVE_VOLUME | 1.5 | Relative volume exceeds threshold |
| SUPPORT_BUFFER | 0 | Close breaks prior support |
| MARKET_DROP | 0 | NIFTY or sector declines beyond threshold |
| REQUIRED | 4 | Minimum bearish conditions for fall warning, allowed 4–7 |
| BEARISH_COUNT | 3 | Minimum for BEARISH below the warning threshold |
| BULLISH_RSI | 55 | Higher RSI with positive VWAP and EMA gaps yields BULLISH if no bearish signal |
| LOOKBACK, VOLUME_WINDOW | 10, 20 | Changing feature windows requires matching BEL artifacts |

Other cases return NEUTRAL. Confidence is the bearish condition count divided by seven. The response includes named indicators, levels and UTC input time.

## Offline use

From the .NET root, TrainBel.ps1 runs baseline evaluation first. TrainBel.ps1 -Fit regenerates only the BEL experimental dataset, evaluation and boosters. The completed training used the fixed date range above. See [baseline results](BEL_Baseline_Results.md) and [model evaluation](BEL_Model_Evaluation_Report.md). Restart Python after any artifact refresh.

Start the adapter from the Python project and the API from the .NET project in separate terminals.

~~~powershell
.\.venv\Scripts\python.exe -m uvicorn src.bel_api:app --host 127.0.0.1 --port 8188
~~~

~~~powershell
dotnet run --project nifty/NseMcpApi.csproj --no-launch-profile -- --environment Development --urls http://127.0.0.1:5193 --SmartApi:HostedCollectorEnabled=false --Bel:LiveEnabled=false
~~~

The adapter URL is configurable through MLInference:BelBaseUrl. The following call writes any new predictions to PredictionHistory.

~~~powershell
Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5193/api/prediction/bel/intraday -ContentType application/json -Body '{"symbol":"BEL","asOfUtc":"2026-12-24T08:30:00Z"}'
~~~

Both historical requests returned HTTP 200. The 57-bar prefix ended at 08:25 UTC. The first call reported 178 ms inside Python, DOWN 46.12%, SIDEWAYS 12.34%, UP 41.54% and SUDDEN_FALL_RISK 57.83%. Four rules triggered the same warning. Price was below VWAP, EMA9 below EMA20, RSI below 45 and market confirmation negative. Support was 409.25 and resistance 414.70. These experimental scores are uncalibrated.

## Persistence and events

The existing unique key includes symbol, version and input time. Type is encoded in BEL-DIRECTION- or BEL-RISK- plus the first 16 hex digits of the artifact hash. The full SHA-256 is stored separately. One SaveChanges call commits new rows together. SQL verified one row per type after two identical calls. The eight-character class limit requires FALL for SUDDEN_FALL_RISK. For BEL-RISK only, DownProbability stores fall probability, UpProbability its NORMAL complement and SidewaysProbability an unused zero. Never aggregate those fields with directional scores. Existing NIFTY history queries filter NIFTY V1.

Connect to /hubs/market and invoke SubscribeBel. PredictionCompleted carries symbol, modelType (DIRECTION or SUDDEN_FALL), modelVersion and the typed combined result. New rows publish after commit. Notifications are best effort with no durable replay. UnsubscribeBel leaves the group.

The solution build passed with zero errors and warnings. All 89 .NET tests and 399 Python tests passed, including 163 Python subtests. Original V1 model, ordered schema and raw NIFTY CSV SHA-256 checks matched the initial values. No schema migration or trading operation was performed.
