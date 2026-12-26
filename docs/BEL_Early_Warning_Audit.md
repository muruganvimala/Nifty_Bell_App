# BEL early-warning audit

## Before implementation

Paths A, I and T refer to backend/NiftyPrediction.Application, backend/NiftyPrediction.Infrastructure and backend/NiftyPrediction.Tests. Python paths are relative to NiftyLightGBM_App. UI is app/frontend/src/app in that project. Status describes the initial application. The last column describes existing coverage before this change.

| Capability | Existing path | Implementation and status | Required change | Prior tests |
|---|---|---|---|---|
| 1. BEL minute features | UI/market.ts, src/bel_baseline.py | PARTIAL. Minute chart overlays only. Python uses five-minute bars. | Add an application-layer minute analysis. | UI/market-interval.spec.ts covers chart indicators. |
| 2. One-minute return | src/bel_baseline.py | MISSING. ret is a five-minute change. | Compare current close with one minute earlier. | No minute return test. |
| 3. Three- and five-minute returns | src/bel_baseline.py | PARTIAL. One five-minute change on the five-minute grid. | Add both rolling horizons at every minute. | integration_tests/test_bel.py covers five-minute causality. |
| 4. Relative-volume acceleration | A/BelPressure.cs | PARTIAL. Current volume versus previous 20 five-minute bars. | Compute minute ratio and change from previous ratio. | T/BelPressureTests.cs checks the volume boundary. |
| 5. VWAP failure | A/BelPressure.cs | PARTIAL. Five-minute trap checks include loss and reclaim. | Flag minute crosses. | T/BelPressureTests.cs trap cases. |
| 6. VWAP slope | A/BelPressure.cs | PARTIAL. Five-minute first difference. | Reuse for completed minutes. | Five-minute maximum score tests. |
| 7. Support break | A/BelPressure.cs, UI/market.ts | PARTIAL. Prior-ten low overlay and five-minute break. | Score one-minute closes versus prior levels. | Five-minute break and minute overlay tests. |
| 8. EMA crossover | A/BelPressure.cs, UI/market.ts | PARTIAL. Relative position and plots. | Compare consecutive EMA spreads. | Overlay tests only for minutes. |
| 9. RSI deterioration | A/BelPressure.cs | PARTIAL. RSI level only. | Add delta and configurable level. | Flat and directional five-minute RSI. |
| 10. Tick-side flow | I/BelLiveCollector.cs, A/LiveCandleAggregation.cs | NOT_SUPPORTED. Price and day volume deltas lack an aggressor side. | Leave trade-side pressure absent. | T/BelTests.cs tests quantity deltas, not trade side. |
| 11. Book imbalance | I/BelLiveCollector.cs | NOT_SUPPORTED by the stored feed. Mode 2 decoder retains no validated book. | Omit book points until reliable snapshots and tests exist. | No book tests. |
| 12. Index confirmation | I/BelUniverse.cs, A/BelPressure.cs | PARTIAL. Five-minute NIFTY, BANKNIFTY and PSE. Only BEL minutes are consistently collected. | Align most recent completed five-minute index interval. | T/BelPressureTests.cs includes partial context. |
| 13. Configurable warning | A/BelPressure.cs | MISSING. Existing pressure bands are five-minute classifications. | Separate symmetric minute scoring and confirmation settings. | Existing tests only cover pressure bands. |
| 14. SignalR warning | nifty/Hubs/MarketHub.cs | MISSING. Candle, prediction, pressure and status messages only. | Add event in existing BEL group after persistence. | UI/market-interval.spec.ts covers finalized candles. |
| 15. Angular warning | UI/market-dashboard.component.ts | MISSING. Five-minute model and pressure cards. | Show time, evidence and confirmation separately in all modes. | UI/market-dashboard.spec.ts covers charts and replay. |

The [Angel One WebSocket SDK](https://github.com/angel-one/smartapi-python/blob/main/SmartApi/smartWebSocketV2.py) has richer snapshot parsing including book levels. This project has no verified, time-aligned series of those fields. Aggregate volume cannot identify the aggressor. No depth or trade-side score is inferred.

## Implementation plan

Reuse the existing repository, session calendar, indicators, pressure service, prediction history, BEL controller and hub. Add a causal minute service and a read-only session query. Keep live evaluation on the persistence side of the collector queue. Display warnings with their observation time and unavailable evidence. Test temporal alignment and both scoring directions before examining historical outcomes. No model input, artifact, database schema or trading operation needs to change.

## Delivered analysis

GET /api/prediction/bel/early-warning?asOfUtc=2026-12-24T08:30:00Z returns the eligible session prefix. Each result contains the minute start (timestampUtc), completion (completedUtc), scores, classifications, contributing reasons, indicators, context start and confirmation fields. The last item can predate the requested cutoff when coverage breaks. The UI only displays a result for the exact completed minute. Empty results can indicate a closed market, warm-up or missing bars.

- A/BelEarlyWarningService.cs validates a complete, unique UTC prefix starting at 09:15 IST. Accepted quality levels are HistoricalValidated, Observed and Complete. Missing, fractional or negative BEL volume, invalid OHLC, sparse bars and gaps end the prefix. No interpolation or index sentinel applies. Two consecutive relative-volume observations require 22 minutes. A full session yields 354 results, starting at 09:37 IST.
- A/BelPressure.cs supplies the shared causal indicator sequence for both intervals. Returns are close ratios minus one over 1, 3 and 5 minutes. Relative volume divides shares by the preceding 20-bar mean. Acceleration is the change in this ratio. Undefined denominators suppress results. Typical-price VWAP resets at open. Its distance is close/VWAP minus one. Slope is a price difference. VWAP and EMA cross fields use consecutive price-minus-VWAP and EMA9-minus-EMA20 spreads. RSI and ATR use 14-period Wilder smoothing. Negative RSI change indicates deterioration. Range expansion is true range divided by the preceding ATR. Levels exclude the current bar and span ten earlier bars.
- The latest closed five-minute index bucket supplies open-to-close directions. Only PSE contributes a market point. PartialContext identifies missing indexes. No older index bucket is silently carried forward. No order book point is awarded. Tick-side pressure remains unsupported.
- Each direction receives two points for its own level break and two for volume strictly above the configured multiple. One point each uses price relative to VWAP, VWAP slope, EMA ordering, RSI, three-minute return sign and PSE direction. Rise uses the opposite conditions and RSI above 100 minus WeakRsi. The maximum is 10. Default score bands are NORMAL 0–2, WATCH 3–4, EARLY_FALL_WARNING or EARLY_RISE_WARNING 5–6 and STRONG_FALL_WARNING or STRONG_RISE_WARNING 7–10.

Optional .NET settings under Bel bind in nifty/Program.cs.

~~~json
{
  "Bel": {
    "EarlyWarning": {
      "RelativeVolume": 2,
      "WeakRsi": 45,
      "Watch": 3,
      "Warning": 5,
      "Strong": 7,
      "RiskThreshold": 0.5,
      "SellingPressureThreshold": 5
    }
  }
}
~~~

I/EfPredictionHistoryStore.cs reads existing measured BEL-RISK rows. The combined label requires the minute fall score to reach Warning, the stored fall probability to reach RiskThreshold and the existing five-minute selling-pressure score to reach SellingPressureThreshold. All conditions are inclusive. The probability and baseline must correspond to the same latest completed five-minute bucket. PredictionTimeUtc and any AsOfUtc must be no later than the minute close. NO_TRADE means a condition failed. See [the walk-forward evaluation](BEL_Early_Warning_Threshold_Evaluation.md). UNAVAILABLE means a required input was missing. A later historical rerun cannot manufacture an earlier confirmation. The detector does not invoke the five-minute models. A timely five-minute inference must be run separately to supply confirmation.

I/BelLiveCollector.cs publishes BelEarlyWarningUpdated through nifty/Hubs/MarketHub.cs to the existing BEL group after a new finalized minute is persisted. Work stays off the socket receive loop. A five-minute bucket or index can arrive later than the BEL minute at the same boundary. The first update may lack context. A later HTTP refresh can supply closed index bars, but cannot backdate prediction times. There is no separate warning table. The UI uses market-feed.service.ts, market.ts and market-dashboard.component.ts, HTML and CSS. Both chart intervals show the separate minute panel. Select HISTORICAL, 24 December 2026 and 14:00 IST to reproduce the example.

## Verification and limitations

The local Angular proxy returned HTTP 200 with 264 results through 14:00 IST. BEL closed at 410 on the 13:59 bar. Fall score 6, rise score 0, EARLY_FALL_WARNING, five-minute selling score 5. The saved prediction for that historical candle was generated later, so the aligned probability was null and combined status UNAVAILABLE. The 264 results matched the same prefix from the full-day request.

Run `node docs/check-bel-warnings.mjs` from the .NET root with the API on 5193. This diagnostic uses real historical SQL candles for 19 November through 24 December 2026, 25 sessions, 8,685 scored minutes and 8,610 with three subsequent completed minutes. For this exploratory test, a move means the close three minutes later is at least 0.30% from the warning close in the indicated direction. The user did not specify a size or lead time. These thresholds are evaluation choices only. Results count overlapping minute windows individually.

| Score ≥ 5 | Actual qualifying windows | Alerts | Hits | Precision | Recall |
|---|---:|---:|---:|---:|---:|
| Fall | 38 | 2,587 | 17 | 0.66% | 44.74% |
| Rise | 89 | 2,056 | 28 | 1.36% | 31.46% |

The high false-alarm rate does not support reliable advance detection. No minute had a contemporaneous paired five-minute risk prediction, so combined performance is unknown. This historical check cannot establish when a move began, latency of actual data delivery or live reliability. Evaluate later untouched sessions with contemporaneous predictions before operational use.

The .NET build passed without warnings or errors. All 110 .NET tests passed. T/BelEarlyWarningTests.cs adds 14 scenarios covering both directions, delayed context, returns, crossovers, volume and gap validation, thresholds, time leakage and all three confirmation conditions. The Angular production build passed and all 26 tests passed. UI/market-interval.spec.ts tests replay, future events and stale-warning clearing. SignalR events were simulated. No live collection, orders, migrations, model training or SQL writes were needed. SHA-256 values matched both BEL boosters and the NIFTY model, schema and original CSV.
