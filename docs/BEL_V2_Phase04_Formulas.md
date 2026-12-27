# BEL V2 Phase 4 · Snapshot-based order-flow imbalance

[Cont, Kukanov and Stoikov, The Price Impact of Order Book Events, §2.1](https://arxiv.org/pdf/1011.6402#page=4) defines signed changes in displayed best queues. We verified the indicator signs, including equality on both terms. The available observations are successive SmartAPI Snap Quotes. Multiple events can net out between them. The following substitutions produce a snapshot estimate. They cannot identify individual orders, trades, cancellations, participants or intent.

## Best quotes

Let old and new denote consecutive accepted full books. Quantities are in shares. The ask contribution represents supply before subtraction.

| Price movement | Bid contribution B | Ask contribution A |
|---|---:|---:|
| Higher | new bid size | −old ask size |
| Equal | new bid size − old bid size | new ask size − old ask size |
| Lower | −old bid size | new ask size |

Raw OFI e = B − A. Positive means net visible demand, negative means net visible supply. A zero net can hide large movements. Sum e from the session baseline for cumulative OFI. A loss invalidates the unobserved interval, so this series restarts at each continuity break. It cannot reconstruct a whole session after a late start.

| Fixture | Previous bid / ask | Current bid / ask | B | A | e | Tested |
|---|---|---|---:|---:|---:|---|
| 1 | 100×1000 / 100.05×1200 | 100×1400 / 100.05×900 | 400 | −300 | 700 | Pass |
| 2 | 100×1000 / 100.05×1200 | 99.95×800 / 100×1500 | −1000 | 1500 | −2500 | Pass |

## Experimental three- and five-level measures

Merge the two price-sorted ladders per side up to rank k. For matching prices use size difference even when rank moved. Inside the overlapping visible range count additions at new size and removals at negative old size. Beyond the opposite cutoff count boundary entries and exits separately and omit them from net flow. A level leaving top three can still be in top five. Even an interior disappearance cannot prove a cancellation.

Net sums bid changes minus ask changes. Weighted net multiplies each change by configurable distance from the best in ranks, with defaults 1, .8, .6, .4, .2. Use current rank for matched or added prices and former rank for removals. Both are share measures separate from level-one OFI. No new order identifiers are assumed.

## Causal windows and units

Each rolling window ends at the newest accepted receipt time t and includes observations in [t−W,t]. Statistics are as of that update. The REST age check withholds a stale view between updates.

- Prior depth per comparison is previous best bid size plus previous best ask size. Normalized OFI is latest e divided by mean prior depth for comparisons in that window. Latest uses the shortest window. A just-arrived size cannot normalize its own change.
- Signed ratio is sum(e) / sum(|B|+|A|). The triangle inequality bounds it in [−1,1]. It is dimensionless. Neither raw shares nor Z are clipped.
- Z uses (latest e − preceding mean) / preceding population standard deviation in the same window before inserting e. Require two preceding points and positive dispersion. For 100, 200, 400 the last Z is 5. Average, population standard deviation, positive and signed negative sums, extrema and least-squares slope of e on elapsed receipt seconds include the current observation. Missing sign extrema and undefined quotients are null.
- Coverage is first-to-last observed span / W. Frequency is accepted comparisons / W. A capacity eviction invalidates classification while the lost point belongs to the window. Coverage measures elapsed span, never unobserved exchange event completeness.
- Change is eᵢ − eᵢ₋₁. Rate vᵢ is change / elapsed seconds hᵢ. Local acceleration is 2(vᵢ − vᵢ₋₁)/(hᵢ + hᵢ₋₁) in shares/s². Each window reports this endpoint derivative only with at least three observations. Buying and selling use the same derivative on max(e,0) and max(−e,0). Same-time observations retain valid OFI but undefined rates stay null.
- Best queue size differences / h measure liquidity rates. Spread change / h uses INR/s. Microprice direction is the sign of the change in the [Phase 3 microprice](BEL_V2_Phase03_OrderBook.md). Price response is concurrent midpoint change / e in INR/share of flow, with no forward return.
- Consecutive like-signed OFI contributes to pressure duration, starting at the first observation of the run. Divergence flags opposing midpoint and OFI changes, or an unchanged latest midpoint during a sustained positive or negative run (default 3 seconds). This last test is a single flat midpoint step. No reversal is guaranteed.

## Decisions and measurement limits

The shortest window needs at least ten observations, 80% coverage, no active capacity loss and nonzero gross change. Absolute signed ratio below .25 gives NEUTRAL_FLOW. At .25 use BUY_FLOW or SELL_FLOW by sign and at .60 use STRONG_BUY_FLOW or STRONG_SELL_FLOW. A raw sign flip opposing a directional window takes precedence as FLOW_REVERSAL_UP or FLOW_REVERSAL_DOWN. Conditions and conflicting midpoint or raw direction accompany the classification. A baseline, insufficient evidence, stale book or missing feed cannot produce a directional class. Thresholds are research defaults only.

Mode 2 BelQuoteDecoder remains the sole source of candle volume. It differences the provider cumulative count, with a new subscription baseline, session checks and suppression of negative corrections. Mode 3 displays last price, last size, total and a separate unsigned within-segment change and shares/s. Missing or decreasing counts yield null change. They never augment Mode 2. Shares/s cannot measure trades/s. The feed lacks a reliable aggressor flag or evidence linking all intervening volume to one quote. DirectionSource stays UNKNOWN and SignedVolumeDelta remains null. EXCHANGE_PROVIDED, QUOTE_RULE_ESTIMATE, TICK_RULE_ESTIMATE and CANDLE_ESTIMATE are reserved enum values only.
