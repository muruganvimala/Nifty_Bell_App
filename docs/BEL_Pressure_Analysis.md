# BEL five-minute pressure analysis

POST /api/prediction/bel/pressure reads MarketCandles without saving predictions or loading ML artifacts. Send a UTC cutoff.

```json
{"symbol":"BEL","asOfUtc":"2026-12-24T08:30:00Z"}
```

The cutoff includes bars completed by that instant. TimestampUtc identifies the last bar's start. HTTP 400 indicates invalid request fields. HTTP 422 covers future times, closed sessions, invalid data and insufficient warm-up. The engine requires at least 22 contiguous finalized five-minute bars from 09:15 IST, covering two consecutive relative-volume measurements against 20 prior bars each. Earliest cutoff is 11:05 IST, latest 15:30 IST. Only Complete and HistoricalValidated qualify. BEL volume must be measured in whole shares. A zero denominator rejects analysis.

## Reading the result

Support and resistance are the lowest low and highest high of the previous ten bars. VWAP accumulates typical price times volume within the session. Slope is the change from the prior bar. EMA uses spans 9 and 20. RSI uses exponential smoothing at 1/14, returning 50 for a flat series. The three indices use their own aligned open-to-close changes. Two agreeing directions confirm the market. Missing context is explicitly marked PartialContext and missing PSE awards neither point.

Each score adds two for a close through its level and two for volume strictly above twice the preceding 20-bar mean. Both sides can receive volume points. The remaining five points use price versus VWAP, VWAP slope, EMA ordering, RSI above 60 or below 40, and PSE direction. Each side exposes its own evidence. TriggeredConditions combines the leading side's evidence with trap evidence. Equal non-neutral scores give Mixed. Strong uses Abnormal and extreme uses Institutional as descriptive labels only. OHLCV cannot identify participants or their intentions. IsTradeCandidate always remains false.

Optional configuration in the .NET application follows these defaults.

```json
{"Bel":{"Pressure":{"Watch":3,"Strong":5,"Extreme":7,"BreakoutVolumeMultiple":2,"WickFraction":0.4}}}
```

The breakout volume multiple governs confirmation only. The scoring volume threshold stays fixed at 2. Thresholds must increase and fit within 1–9.

## Confirmation and traps

A fresh close through a level is pending. The next completed bar tests the original frozen level, returned as TestedLevel. A genuine break needs the original close through the level on sufficient relative volume, a retest bar entirely beyond that level with lower volume, both closes on the correct side of VWAP and a new high or low. Unconfirmed indicates failure of at least one test. The prior candidate takes precedence over a fresh pending signal. BreakoutConditions lists passed checks.

A trap can begin with a wick through the prior level. A long wick spans at least 40% of range by default. A weak close is in the opposite half of the bar. For a bull trap the next bar closes below resistance, is red with higher volume and loses VWAP or touches resistance and fails. For a bear trap the next bar reclaims support on lower volume and crosses above VWAP. Total volume changes are proxies because the data has no aggressor-side quantities. TrapConfidence is a heuristic, zero without a trap and 0.8 for a qualifying pattern. It reaches 1 for a long upper wick with a finish below VWAP or a long lower wick with a green reclaim. It has no probability calibration.

## Historical verification

On 24 December 2026 at 14:00 IST the endpoint returned HTTP 200 with 13:55 IST input, buying 0, selling 5, AbnormalSellingPressure, all three indices bearish and no trap. A Saturday request returned 422. No live collection was started. The solution built without warnings or errors and 96 .NET tests passed.
