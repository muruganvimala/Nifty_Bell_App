# BEL sudden movements | historical evaluation | 28 December 2026

**Research only. Keep NO_TRADE.** None of the comparisons establishes prospective utility. All sessions were previously inspected. The daily opening prefix rule disproportionately loses early minutes and gapped sessions. Outcomes overlap. Average precision (AP) is the stepwise PR area, not a calibrated probability.

## Population and walk-forward protocol

SQL Server NiftyMarketData contained 44,310 BEL minutes across 122 observed sessions from 1 July to 24 December 2026. There were 36 complete days, 1,440 absent slots within observed days and zero duplicate starts. Entirely missing days are outside that calculation.

Use expanding chronological reference histories of 60, 80 and 100 sessions. Score respectively 24 September-23 October (20 days), 26 October-23 November (20), 25 November-24 December (22). Phase 8 fits no model or tuned threshold. Indicators update from observations available by the decision, with only prior days for clock-volume normalization. Every forward target remains inside its session, so boundary-crossing labels are purged. The reference population grows without retraining the frozen models. A/B and five-minute risk comparisons are further restricted to common post-training and post-validation times after 18 November. No historical order book or derivatives were supplied.

The 62 test sessions provided 19,430 valid inputs before outcome exclusions. The primary grid includes valid price data even during regime persistence. Matched panels require confirmed trend, synchronized context and existing rules, so their denominators differ. Compare methods only within one panel, direction and target.

## Emitted lifecycle warnings

A positive minute means the terminal closing price moved at least 0.30% from that minute's close. Alerts count new WARNING transitions. Precision and recall below are minute metrics. Only early counts are distinct advance successes. Late includes first matching warnings at or after onset and moves detected or confirmed during the event without an advance hit. No late detections are counted as early.

direction | h | n | positives | prevalence | alerts | tp | precision | recall | f1 | fpr | falsePerSession | coverage | events | early | late | miss | duplicates
--- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | ---
FALL | 1 | 19368 | 5 | 0.03% | 947 | 0 | 0.00% | 0.00% | 0.00% | 4.89% | 15.274 | 4.89% | 5 | 0 | 4 | 1 | 0
RISE | 1 | 19368 | 21 | 0.11% | 800 | 0 | 0.00% | 0.00% | 0.00% | 4.14% | 12.903 | 4.13% | 20 | 0 | 20 | 0 | 0
FALL | 3 | 19244 | 64 | 0.33% | 943 | 3 | 0.32% | 4.69% | 0.60% | 4.90% | 15.161 | 4.90% | 42 | 0 | 42 | 0 | 0
RISE | 3 | 19244 | 151 | 0.78% | 798 | 5 | 0.63% | 3.31% | 1.05% | 4.15% | 12.790 | 4.15% | 87 | 3 | 84 | 0 | 0
FALL | 5 | 19120 | 197 | 1.03% | 933 | 10 | 1.07% | 5.08% | 1.77% | 4.88% | 14.887 | 4.88% | 102 | 6 | 85 | 11 | 0
RISE | 5 | 19120 | 307 | 1.61% | 788 | 14 | 1.78% | 4.56% | 2.56% | 4.11% | 12.484 | 4.12% | 132 | 10 | 118 | 4 | 0
FALL | 10 | 18810 | 654 | 3.48% | 919 | 28 | 3.05% | 4.28% | 3.56% | 4.91% | 14.371 | 4.89% | 169 | 15 | 142 | 12 | 1
RISE | 10 | 18810 | 787 | 4.18% | 772 | 26 | 3.37% | 3.30% | 3.34% | 4.14% | 12.032 | 4.10% | 164 | 17 | 139 | 8 | 3

### Lead in minutes among advance hits

direction | h | early | mean | p10 | median | p90 | barrierMean | barrierP10 | barrierMedian | barrierP90
--- | --- | --- | --- | --- | --- | --- | --- | --- | --- | ---
FALL | 1 | 0 | -- | -- | -- | -- | -- | -- | -- | --
RISE | 1 | 0 | -- | -- | -- | -- | -- | -- | -- | --
FALL | 3 | 0 | -- | -- | -- | -- | -- | -- | -- | --
RISE | 3 | 3 | 1.667 | 1.200 | 2.000 | 2.000 | 3.000 | 3.000 | 3.000 | 3.000
FALL | 5 | 6 | 2.500 | 2.000 | 2.500 | 3.000 | 4.333 | 4.000 | 4.000 | 5.000
RISE | 5 | 10 | 2.000 | 1.000 | 2.000 | 3.000 | 4.300 | 3.000 | 4.500 | 5.000
FALL | 10 | 15 | 3.467 | 2.000 | 3.000 | 5.600 | 6.467 | 4.400 | 7.000 | 8.000
RISE | 10 | 17 | 3.765 | 1.600 | 4.000 | 5.400 | 6.471 | 3.600 | 7.000 | 9.000

### Excursions after emitted warnings

MFE and MAE are unsigned magnitudes relative to the decision close. They are descriptive movements without execution or costs.

direction | h | meanMFE | meanMAE | maxMFE | maxMAE
--- | --- | --- | --- | --- | ---
FALL | 1 | 0.04% | 0.04% | 0.30% | 0.35%
RISE | 1 | 0.04% | 0.05% | 0.36% | 0.37%
FALL | 3 | 0.07% | 0.07% | 0.43% | 0.42%
RISE | 3 | 0.08% | 0.07% | 0.56% | 0.43%
FALL | 5 | 0.09% | 0.09% | 0.79% | 0.55%
RISE | 5 | 0.10% | 0.09% | 0.67% | 0.44%
FALL | 10 | 0.13% | 0.13% | 1.41% | 0.78%
RISE | 10 | 0.14% | 0.13% | 0.76% | 0.76%

## Five-minute comparison across label definitions

direction | target | n | positives | alerts | precision | recall | events | early | late | miss
--- | --- | --- | --- | --- | --- | --- | --- | --- | --- | ---
VOLATILITY_EXPANSION | range | 19120 | 2206 | 839 | 15.73% | 5.98% | 460 | 37 | 256 | 167
FALL | close | 19120 | 197 | 933 | 1.07% | 5.08% | 102 | 6 | 85 | 11
FALL | excursion | 19120 | 462 | 933 | 2.36% | 4.76% | 177 | 10 | 142 | 25
FALL | first | 19120 | 462 | 933 | 2.36% | 4.76% | 177 | 10 | 142 | 25
RISE | close | 19120 | 307 | 788 | 1.78% | 4.56% | 132 | 10 | 118 | 4
RISE | excursion | 19120 | 738 | 788 | 4.06% | 4.34% | 240 | 15 | 194 | 31
RISE | first | 19120 | 735 | 788 | 4.06% | 4.35% | 240 | 15 | 194 | 31

For expansion the signal is current true range at least twice prior ATR. It is a volatility reference, separate from either directional service. The range row uses realized future width as excursion. The three-minute and ten-minute results use the same target conventions.

## Frozen comparisons on identical rows

Five minutes, 0.30% terminal close. Rules use the original directional score >=5. Price, Context and Regime are cumulative raw V2 score ablations at 5 without lifecycle suppression. Emitted is the timestamp of actual V2 warning creation under persistence and cooldown. Risk is the frozen five-minute model at 0.50 evaluated only at its completed candle end. A and B use continuous frozen one-minute outputs and a diagnostic 0.50 cutoff. Neither has an approved deployment threshold. No probability adjustments. A predicts a three-minute close and B an ATR excursion, while Risk has its own 15-minute training target. These are transfer comparisons against a common label. Missing precision means no alerts.

direction | panel | method | n | positives | alerts | precision | recall | f1 | ap | fpr | falsePerSession | events | early | duplicates
--- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | ---
FALL | minutes | Rules | 19054 | 197 | 5614 | 0.98% | 27.92% | 1.89% | 0.010 | 29.48% | 89.661 | 102 | 17 | 27
FALL | minutes | Price | 19054 | 197 | 3826 | 0.89% | 17.26% | 1.69% | 0.010 | 20.11% | 61.161 | 102 | 13 | 12
FALL | minutes | Context | 19054 | 197 | 7226 | 0.80% | 29.44% | 1.56% | 0.009 | 38.01% | 115.613 | 102 | 20 | 24
FALL | minutes | Regime | 19054 | 197 | 8064 | 0.93% | 38.07% | 1.82% | 0.010 | 42.37% | 128.855 | 102 | 25 | 35
FALL | minutes | Emitted | 19054 | 197 | 933 | 1.07% | 5.08% | 1.77% | 0.010 | 4.89% | 14.887 | 102 | 6 | 0
FALL | matched | Rules | 1292 | 13 | 373 | 1.61% | 46.15% | 3.11% | 0.014 | 28.69% | 14.680 | 13 | 4 | 0
FALL | matched | Price | 1292 | 13 | 275 | 1.09% | 23.08% | 2.08% | 0.013 | 21.27% | 10.880 | 13 | 1 | 0
FALL | matched | Context | 1292 | 13 | 519 | 0.96% | 38.46% | 1.88% | 0.012 | 40.19% | 20.560 | 13 | 3 | 0
FALL | matched | Regime | 1292 | 13 | 574 | 1.22% | 53.85% | 2.39% | 0.013 | 44.33% | 22.680 | 13 | 4 | 0
FALL | matched | Emitted | 1292 | 13 | 66 | 4.55% | 23.08% | 7.59% | 0.018 | 4.93% | 2.520 | 13 | 2 | 0
FALL | matched | Risk | 1292 | 13 | 585 | 1.20% | 53.85% | 2.34% | 0.011 | 45.19% | 23.120 | 13 | 2 | 0
FALL | matched | A | 1292 | 13 | 0 | -- | 0.00% | 0.00% | 0.016 | 0.00% | 0.000 | 13 | 0 | 0
FALL | matched | B | 1292 | 13 | 0 | -- | 0.00% | 0.00% | 0.009 | 0.00% | 0.000 | 13 | 0 | 0
RISE | minutes | Rules | 19054 | 304 | 4761 | 2.10% | 32.89% | 3.95% | 0.018 | 24.86% | 75.177 | 131 | 29 | 54
RISE | minutes | Price | 19054 | 304 | 2979 | 1.61% | 15.79% | 2.92% | 0.016 | 15.63% | 47.274 | 131 | 20 | 10
RISE | minutes | Context | 19054 | 304 | 5981 | 1.79% | 35.20% | 3.40% | 0.017 | 31.33% | 94.742 | 131 | 30 | 54
RISE | minutes | Regime | 19054 | 304 | 6980 | 1.85% | 42.43% | 3.54% | 0.018 | 36.54% | 110.500 | 131 | 40 | 66
RISE | minutes | Emitted | 19054 | 304 | 788 | 1.78% | 4.61% | 2.56% | 0.016 | 4.13% | 12.484 | 131 | 10 | 0

Market context and trend points increased raw recall and alert volume. On the broad minute panel, fall precision remained below the base rate. The matched panel contains only 13 positive minutes. Two early events among the 13 cannot qualify the alert. No hard trend filter is used.

## Breakdown of emitted five-minute warnings on the minute panel

direction | group | label | n | positives | alerts | tp | precision | recall | falsePerSession
--- | --- | --- | --- | --- | --- | --- | --- | --- | ---
FALL | period | 12to14 | 7440 | 72 | 388 | 4 | 1.03% | 5.56% | 6.194
FALL | period | after14 | 4612 | 24 | 221 | 0 | 0.00% | 0.00% | 3.565
FALL | period | before12 | 7002 | 101 | 324 | 6 | 1.85% | 5.94% | 5.129
FALL | fold | 60 | 6079 | 63 | 294 | 4 | 1.36% | 6.35% | 14.500
FALL | fold | 80 | 6078 | 64 | 298 | 2 | 0.67% | 3.12% | 14.800
FALL | fold | 100 | 6897 | 70 | 341 | 4 | 1.17% | 5.71% | 15.318
FALL | trend | SIDEWAYS | 8658 | 74 | 419 | 1 | 0.24% | 1.35% | 6.742
FALL | trend | STRONG_DOWNTREND | 2992 | 37 | 256 | 6 | 2.34% | 16.22% | 4.630
FALL | trend | STRONG_UPTREND | 2775 | 45 | 27 | 0 | 0.00% | 0.00% | 0.491
FALL | trend | WEAK_DOWNTREND | 2345 | 27 | 163 | 3 | 1.84% | 11.11% | 2.581
FALL | trend | WEAK_UPTREND | 2284 | 14 | 68 | 0 | 0.00% | 0.00% | 1.097
FALL | volatility | EXTREME_VOLATILITY | 1062 | 14 | 43 | 0 | 0.00% | 0.00% | 0.705
FALL | volatility | HIGH_VOLATILITY | 2572 | 36 | 135 | 4 | 2.96% | 11.11% | 2.113
FALL | volatility | LOW_VOLATILITY | 8221 | 80 | 426 | 4 | 0.94% | 5.00% | 6.806
FALL | volatility | NORMAL_VOLATILITY | 7197 | 67 | 328 | 2 | 0.61% | 2.99% | 5.258
FALL | volatility | UNKNOWN | 2 | 0 | 1 | 0 | 0.00% | -- | 0.500
FALL | structure | BREAKDOWN_CANDIDATE | 172 | 0 | 1 | 0 | 0.00% | -- | 0.024
FALL | structure | BREAKOUT_CANDIDATE | 190 | 10 | 0 | 0 | -- | 0.00% | 0.000
FALL | structure | MARKET_SHOCK | 186 | 7 | 2 | 0 | 0.00% | 0.00% | 0.047
FALL | structure | POST_FALL_CONSOLIDATION | 2903 | 50 | 201 | 4 | 1.99% | 8.00% | 3.177
FALL | structure | RANGE_COMPRESSION | 5757 | 39 | 290 | 2 | 0.69% | 5.13% | 4.645
FALL | structure | RECOVERY_CANDIDATE | 950 | 18 | 13 | 1 | 7.69% | 5.56% | 0.214
FALL | structure | TREND_CONTINUATION | 1614 | 13 | 61 | 1 | 1.64% | 7.69% | 0.968
FALL | structure | UNKNOWN | 7282 | 60 | 365 | 2 | 0.55% | 3.33% | 5.855
RISE | period | 12to14 | 7440 | 86 | 303 | 8 | 2.64% | 9.30% | 4.758
RISE | period | after14 | 4612 | 55 | 202 | 2 | 0.99% | 3.64% | 3.226
RISE | period | before12 | 7002 | 163 | 283 | 4 | 1.41% | 2.45% | 4.500
RISE | fold | 60 | 6079 | 89 | 254 | 3 | 1.18% | 3.37% | 12.550
RISE | fold | 80 | 6078 | 89 | 256 | 5 | 1.95% | 5.62% | 12.550
RISE | fold | 100 | 6897 | 126 | 278 | 6 | 2.16% | 4.76% | 12.364
RISE | trend | SIDEWAYS | 8658 | 111 | 310 | 3 | 0.97% | 2.70% | 4.952
RISE | trend | STRONG_DOWNTREND | 2992 | 45 | 17 | 0 | 0.00% | 0.00% | 0.315
RISE | trend | STRONG_UPTREND | 2775 | 62 | 230 | 6 | 2.61% | 9.68% | 4.073
RISE | trend | WEAK_DOWNTREND | 2345 | 34 | 67 | 1 | 1.49% | 2.94% | 1.065
RISE | trend | WEAK_UPTREND | 2284 | 52 | 164 | 4 | 2.44% | 7.69% | 2.581
RISE | volatility | EXTREME_VOLATILITY | 1062 | 23 | 43 | 0 | 0.00% | 0.00% | 0.705
RISE | volatility | HIGH_VOLATILITY | 2572 | 40 | 117 | 4 | 3.42% | 10.00% | 1.823
RISE | volatility | LOW_VOLATILITY | 8221 | 127 | 327 | 4 | 1.22% | 3.15% | 5.210
RISE | volatility | NORMAL_VOLATILITY | 7197 | 114 | 301 | 6 | 1.99% | 5.26% | 4.758
RISE | volatility | UNKNOWN | 2 | 0 | 0 | 0 | -- | -- | 0.000
RISE | structure | BREAKDOWN_CANDIDATE | 172 | 2 | 0 | 0 | -- | 0.00% | 0.000
RISE | structure | BREAKOUT_CANDIDATE | 190 | 5 | 0 | 0 | -- | 0.00% | 0.000
RISE | structure | MARKET_SHOCK | 186 | 5 | 1 | 0 | 0.00% | 0.00% | 0.023
RISE | structure | POST_FALL_CONSOLIDATION | 2903 | 48 | 52 | 1 | 1.92% | 2.08% | 0.823
RISE | structure | RANGE_COMPRESSION | 5757 | 67 | 238 | 3 | 1.26% | 4.48% | 3.790
RISE | structure | RECOVERY_CANDIDATE | 950 | 18 | 79 | 0 | 0.00% | 0.00% | 1.411
RISE | structure | TREND_CONTINUATION | 1614 | 35 | 74 | 3 | 4.05% | 8.57% | 1.145
RISE | structure | UNKNOWN | 7282 | 124 | 344 | 7 | 2.03% | 5.65% | 5.435

## Machine-readable tables

Ratios are fractions. Events across different thresholds are separate research labels of the same market, never additive. Panel late counts cover threshold hits only. Full-grid late also includes lifecycle detections. The AP of a binary emitted indicator has only one operating point.

- [grid](BEL_V2_Phase08_Results/grid.csv.gz) -- 280 horizon, threshold, direction and target evaluations. SHA-256 `932e3617a2bdbf3cce0e67ddb50d155563186f219fee9208c677d4c1f2eab480`
- [events](BEL_V2_Phase08_Results/events.csv.gz) -- 103,595 distinct label IDs across configurations, including detection and confirmation times. SHA-256 `bd23c01f25c8a246e4229b08387115bc3090a583d53f5a384a0ffa166716135d`
- [comparison](BEL_V2_Phase08_Results/comparison.csv.gz) -- 432 common-window comparisons for 0.30% and 2 ATR. SHA-256 `2660fcb398b2da55fad15b073cd21fd8d671e6106a47af216266633796db468c`
- [breakdown](BEL_V2_Phase08_Results/breakdown.csv.gz) -- 1,664 strata by fold, time of day and each regime dimension for 0.30% close. SHA-256 `d278da47209f5c4b4403921ca5b290df3332cfb4bbd1258441d275e299d9b542`
