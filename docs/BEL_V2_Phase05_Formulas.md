# BEL V2 Phase 5 · Research formulas

All rules describe visible quotes. No aggressor flag, cancellation feed, order identity, inference probability or position decision is available. Configuration and [API](BEL_V2_Phase05_Liquidity.md) are independent of the prediction and paper paths.

## Clock and baseline

Process every continuous comparison at receipt. The current UTC second is open. For each W in 5, 15, 30, 60, 180, 300 select only occupied seconds from floor(receipt)−W inclusive to floor(receipt) exclusive. Each closed bucket stores observation count, first and last receipt, sums of total bid, total ask, spread and midpoint, min best bid, max best ask and midpoint extremes. Baselines are medians of per-second arithmetic means, giving each occupied second one vote. The even median averages its middle pair. Population volatility is the standard deviation of per-second mean midpoint. Coverage is occupied seconds / W. Retained seconds is the first-to-last receipt span. Intensity is observation count / W. The first configured horizon drives decisions. Require 10 observations and 80% coverage by default. Empty seconds are never filled. Statistics refresh once a second. Instantaneous features and event updates use every aligned observation.

## Disappearance

Drop percent = 100 × (reference − current) / reference. Nonpositive or unavailable reference yields null. A negative result is growth. Change = current visible five-level total − previous total, in shares. Previous-book drops are reported for best, sum of top three, sum of top five and weighted top five using Phase 3 weights 1, .8, .6, .4, .2. Matched drop compares summed quantities only over common prices, with reductions at unchanged prices counted separately. A lost old price past the new worst quote counts as a boundary exit. Other absent old prices count as disappeared. Neither establishes cancellation. These side-specific measures complement the existing [OFI merge](BEL_V2_Phase04_Formulas.md).

Each horizon exposes its current drop from median. The side detector freezes its shortest-window reference on a watch breach so a prolonged reduction cannot normalize itself away. After 3 seconds of continuous evidence, 30%, 50% and 70% define WATCH, HIGH and EXTREME. Clear below 25% with default five percentage point hysteresis. Changes of severity above watch use current depth. A cutoff change is conflicting evidence, not proof of withdrawal.

## Same-best-price replenishment

Track the original peak P and subsequent trough L for each side. Restoration = min(P−L, max(0, current−L)). Percent = 100 × restoration / (P−L). Depth recovery ratio = current / P. Velocity is restored shares / elapsed receipt seconds since trough. Duration and persistence use seconds. A fresh reduction breaks persistence. A positive leg after reduction counts once even over repeated increasing updates. Count legs in the shortest window, retaining at most the most recent 10,000 timestamps. A best-price change or expired reduction resets the episode. A persistent restoration requires 3 seconds by default. No overlapping sum of repeated depth.

## Spread and vacuum

Current spread comes from Phase 3. Ratio = current spread / preceding median. Freeze the denominator through a widening episode. Live trailing median remains available separately. At ratios 1.25, 1.5 and 2.5 emit SPREAD_WIDENING, SPREAD_EXPANSION and EXTREME_SPREAD. Below 1.25 the first recovery reports elapsed duration, then NORMAL_SPREAD. Percentile is 100 × fraction of trailing mean spreads ≤ current. Z = (current − preceding mean) / preceding population SD. Undefined denominators remain null. Phase 4 supplies spread change per second.

| Evidence | Points |
|---|---:|
| Persistent HIGH or EXTREME bid drop | 2 |
| Persistent HIGH or EXTREME ask drop | 2 |
| Spread at least expansion ratio | 1 |
| Negative OFI acceleration on bid stress or positive on ask stress | 1 |
| Falling best-size share on affected side | 1 |
| Rising absolute contemporaneous midpoint response per OFI share | 1 |
| Microprice below mid for bid stress or above for ask stress | 1 |
| Trailing quote intensity ≥ 10/s | 1 |
| No recovered quantity on an affected side | 1 |

Require valid coverage, at least one sustained high drop and score ≥ 4 for a directional or two-sided vacuum. Maximum 11. Configurable thresholds are experimental. Drop speed is visible in adjacent changes and prior-window depletion. There is no separate speed gate. Log opposing OFI, persistent replenishment and cutoff changes as conflicts. Scores never enter model outputs.

## Absorption and defence

Buying candidates require sustained negative best OFI and a stable bid. Selling candidates mirror this with positive OFI and a stable ask. Require valid coverage, both pressure and stable-side observation for the configured persistence, two recent refill legs with an increase in observed leg count, restored size and absolute midpoint response no larger than max(prior median spread, prior midpoint volatility). Volatility units are null for flat baselines. A further refill, or a persistent refill with improving directional microprice, deteriorating opposing flow or lower price impact, can strengthen a candidate. An adverse quote break or excessive adverse move fails it. Loss of pressure, favourable quote departure or time limit ends the observation. Unsigned provider volume change is contextual only. TradeConfirmed stays false.

BelPressure.cs computes candle support and resistance from ten previous bars. These completed bars are not carried by the snapshot callback. For causal quote defence use the preceding window's lowest best bid and highest best ask, separate from the candle levels. Freeze the level at contact with positive size, repeated refills and opposing flow. Return signed distance and displayed quantity there, null if absent. A watch drop or spread expansion weakens defence. An adverse crossing fails it and a later return reclaims it before expiry. No trap logic.

## Divergence

Reuse Phase 4 mid and OFI changes, sustained pressure duration and directional divergence flags. Report falling midpoint plus growing bids, rising midpoint plus growing asks, unchanged midpoint plus sustained loss on either side, negative or positive sustained pressure with a latest midpoint step within median spread, and a lower low or higher high against prior window extrema with opposing OFI change. Duration measures consecutive observations of each type. A single flat step is insufficient for absorption. These observations cannot establish a reversal.
