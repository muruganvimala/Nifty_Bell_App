# BEL-REGIME-1 indicator and decision contract

## Clock and eligibility

UTC decision times map to 09:15–15:30 IST, with minute starts before 15:30. Require one eligible finalized BEL candle per slot from the open, measurable integral volume and an end at or before the cutoff. A gap, duplicate or invalid bar invalidates the remaining prefix. Never bridge the gap. Missing snapshots, undefined expansion or nonpositive ATR produce UNKNOWN. Session history resets each day.

Warm-up is the maximum of MinimumObservations, LongPeriod + 1, twice DmiPeriod + 1, BandPeriod + 1, ReferencePeriod + 21 and 31. Defaults require 51 completed minutes. With Persistence 2, the earliest confirmed trend is 10:07 IST given consistent evidence. A valid input can still have an unknown structure.

## Features

- Reuse BelPressureEngine.Snapshots for EMA 9/20, volume-weighted typical price, ATR14, relative volume against the previous 20 volumes, true range divided by prior ATR and ten preceding lows/highs for support/resistance. VWAP and level distances are close divided by the reference minus one.
- Long EMA starts at first close with weight 2/(LongPeriod+1), default 50 periods. EMA and VWAP slopes are first differences. Rk = close(t)/close(t−k) − 1 for 1, 3, 5, 15 and 30. Compare extrema of the last three bars to the preceding three. Classify close relative to the first 15 bars' range.
- Positive and negative directional movements retain only the larger positive high increase or low decrease. Smooth movements and true range with incremental means capped at period 14. DI± = 100 × smoothed movement / smoothed range. ADX smooths 100 × absolute movement difference / sum starting after the period. Zero denominators yield zero.
- NATR = ATR/close. Percentile = 100 × (lower count + half ties)/30 against preceding NATR values only. Realized volatility is the unannualized square root of summed squared log returns over 20 minutes. Band width = four population standard deviations of closes divided by mean close over 20 minutes. Compression = last five bars' high-low span / ATR. Acceleration = second difference of ATR.
- Drawdown uses the lowest low over 15 bars divided by the highest preceding high from t−15 through the bar before that low, minus one. Bounce = close/that low − 1.
- Compare BEL open-to-close return for the most recently completed aligned five-minute block against each same-block index return by subtraction. Positive is outperformance. NIFTY and BANKNIFTY must both rise or fall to assign broad direction. Opposing or flat readings give MIXED. Prefer DEFENCE for sector direction, otherwise PSE. Compare signs for confirmation or divergence. Missing legs remain null.

## Candidate rules in priority order

Trend uses EMA9/EMA20 − 1. Magnitude below 0.0002 or ADX below 16 gives SIDEWAYS. Otherwise require gap, DI leadership and EMA20 slope to agree for WEAK_UPTREND or WEAK_DOWNTREND. Upgrade to STRONG_UPTREND or STRONG_DOWNTREND with ADX at least 25, correct EMA20 versus long EMA ordering, long slope and VWAP side. Disagreement on direction falls back to SIDEWAYS. Hysteresis reduces the aligned gap threshold by 20% and the ADX threshold for an aligned existing strong trend by 20%.

Volatility percentile at least 97 gives EXTREME_VOLATILITY, at least 80 HIGH_VOLATILITY, at most 20 LOW_VOLATILITY and otherwise NORMAL_VOLATILITY.

Structure | Default condition
---|---
MARKET_SHOCK | Expansion ≥3, relative volume ≥1.5 and absolute R1 ≥0.15%. Retain evidence through the following minute.
RECOVERY_CANDIDATE | Drawdown ≤−0.30%, bounce ≥0.15%, positive R3 and EMA9 slope
POST_FALL_CONSOLIDATION | Same drawdown, compression ≤2.7 and absolute R3 below 0.15%
BREAKOUT_CANDIDATE / BREAKDOWN_CANDIDATE | Close beyond resistance / support with relative volume ≥1
RANGE_COMPRESSION | Compression below 2 and percentile ≤50
TREND_CONTINUATION | Trend agrees with higher highs and lows or lower highs and lows
UNKNOWN | Insufficient evidence

Each dimension changes after two successive matching candidates by default. UNKNOWN clears its track immediately. Gaps reset all tracks. The first confirmation initializes state. Later changes retain previous and current states, first detection, confirmation, elapsed prior duration, evidence and quality. A one-bar reversal cannot backdate a change. The shock hold can confirm a single large event after one more minute and does not imply two shocks.

Market, VWAP, liquidity, OFI, OBI and futures evidence can support or conflict with the price baseline. Advanced observations remain optional annotations because no contemporaneous historical sample qualified a weighting rule. Coverage is available groups divided by 12, independent of confidence.
