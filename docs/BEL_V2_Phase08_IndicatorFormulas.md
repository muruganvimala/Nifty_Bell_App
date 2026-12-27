# Phase 8 features and scoring

Use the [Phase 7 calculation contract](BEL_V2_Phase07_IndicatorFormulas.md) without filling missing minutes. The default minimum is 51 finalized BEL minutes from 09:15 IST. Every classification uses its own cutoff. Earlier complete sessions in the preceding 14 calendar days can contribute same-clock volume. Require at least two for current volume / prior same-slot mean. Previous-session extrema require the immediately preceding configured trading day to be complete. Missing historical context remains null.

## Additional features

- Reuse close returns R1, R3 and R5, EMA9/20/50, DMI, ADX, RSI, session VWAP distance and slope, ATR14 and percentile, opening range, higher/lower extrema and expansion. Rate of change is the fractional return. Acceleration = current R1 minus previous R1. Scale by previous close / previous ATR for ATR-normalized acceleration.
- Body = close minus open. Wicks measure the residual high and low beyond the body. Close position = (close − low)/(high − low), null for a flat range. Signed streak resets on a doji or reversal. Volume changes are first and second differences. Relative volume divides by the preceding 20-bar mean.
- Support and resistance are the preceding ten lows' minimum and highs' maximum. Count tests within 0.05% of each level. Weakening requires two tests and price within 0.10% on the unbroken side. A close through the level is already a movement. The first 15 minutes define the opening range. Release requires prior five-bar compression below two ATR and current expansion ≥1.5.
- Standard Z uses 30 preceding R1 values and population deviation. Robust Z divides distance to median by 1.4826 × median absolute deviation. EW Z uses the preceding mean and variance, then updates mean by 0.1 × residual and variance to 0.9 × (variance + 0.1 × residual²). Zero dispersion gives null. Two one-sided CUSUMs accumulate signed Z less 0.5 with floor zero and reset after a hit at five or loss of scale.

## Independent scores

Use sign +1 for rise and −1 for fall. One point each for accelerating aligned R1, aligned R3, relative volume ≥1.5 with positive volume change, VWAP side, VWAP slope, weakening boundary, aligned extrema, signed statistical anomaly (any Z ≥2 or directional CUSUM ≥5), and directional range release. Context adds one each for broad and sector alignment. Regime adds one for aligned trend. No opposing regime veto. The raw ablations count these groups before lifecycle rules.

Optional fresh evidence adds points for directional OFI acceleration, improving/adverse microprice, opposing-side liquidity loss, spread expansion above 1.5× and fresh futures positioning (short buildup for falls, long buildup or short covering for rises). Other fields remain explanatory. A breach and being outside the opening range are annotations and add no points. Conflicts include opposing momentum, VWAP, broad market and trend. These are research counts without probability calibration.

Defaults in BelV2:Movements are Watch 3, Warning 5, Strong 7, Persistence 2, Cooldown 3, ExpireMinutes 10, Move 0.0015, Confirm 0.003, Volume 1.5 and Anomaly 2. Signed R3 ≥ Confirm takes precedence. Otherwise a breach or signed R1 ≥ Move marks a movement in progress. Only remaining cases can form advance candidates. Retrospective multi-horizon labels are independently configurable.
