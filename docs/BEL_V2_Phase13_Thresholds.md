# Phase 13 · Selective prediction and event evaluation

All cutoffs below are research diagnostics. No cutoff qualified. [All 71 frozen research decisions](BEL_V2_Phase13_Decisions.csv) contain counts, session intervals, coverage and event results. See [calibration](BEL_V2_Phase13_Calibration.md).

## Protocol fixed before scoring

For each of 68 binary tasks and three direction classes, compare 18 thresholds from 0.10 to 0.95 in 0.05 steps. Require the top class for direction. Evaluate probability alone, ≥0.15 margin over the other strongest class, ≤0.10 absolute difference from the other family's raw probability as an uncertainty proxy, and complete selected features. The agreement gate mixes calibrated and raw scales and is only a sensitivity check. A model's missingness indicators remain available in the other gates. Missing required live inputs always abstain.

First rank by supported precision tier, then support, then sum of minute and event F1, fewer false alerts per session and finally higher threshold. Preserve the strongest diagnostic when all candidates fail. Tied zero-alert cases can therefore select 0.95 without demonstrating usefulness. Fold 2 locked 63 probability and 8 agreement policies. No fold-3 reselection. Fold 3 full grid is descriptive only.

Qualifying requires ≥15 eligible sessions, ≥10 alerting sessions, ≥50 minute alerts, ≥30 positive events, ≥20 distinct detections, ≥1% coverage, ≥20% recall at both resolutions, ≤1 false alert per eligible session and lower 95% precision bounds at both resolutions meeting the requested tier. Percentile intervals use 1,000 whole-session resamples with seed 1301. Undefined for precision if fewer than 950 resamples have a denominator. These are marginal research intervals, not guarantees after multiple comparisons.

## Precision claims

|Tier|Fold 2 point precision at both resolutions|Fold 3 point precision at both resolutions|Supported and replicated|
|---|---:|---:|---:|
|70%|180|174|0|
|80%|153|116|0|
|90%|134|87|0|

Each column counts configurations among 5,112 correlated comparisons per split. None even passed the full non-precision support gate. High observed fractions in sparse buckets cannot qualify.

## Locked diagnostic results on fold 3

|Task|Cut|Minute calls|Precision|Recall|Coverage|Detected / events|Event precision|False per eligible session|
|---|---:|---:|---:|---:|---:|---:|---:|---:|
|Base 5m|0.55|2,010|70.1%|78.9%|68.9%|72 / 84|35.3%|6.00|
|ATR expansion 5m|0.40|4,663|48.3%|73.9%|67.4%|228 / 309|31.7%|22.36|
|Fall excursion 0.30% 5m|0.95|0|—|0%|0%|0 / 52|—|0|
|Rise excursion 0.30% 5m|0.15|10|0%|0%|0.14%|0 / 85|0%|0.32|
|Recovery 5m|0.95|0|—|0%|0%|0 / 15|—|0|
|Failed recovery 5m|0.25|495|28.1%|48.8%|17.0%|41 / 63|24.6%|5.73|
|Bull ATR trap 5m|0.30|2|0%|0%|1.0%|0 / 13|0%|0.09|
|Bear ATR trap 5m|0.20|8|37.5%|15.8%|4.2%|3 / 19|37.5%|0.23|
|Direction DOWN 15m|0.35|6,086|38.8%|93.5%|90.8%|139 / 434|34.8%|11.86|
|Direction SIDEWAYS 15m|0.30|81|25.9%|1.2%|1.2%|5 / 732|33.3%|0.45|
|Direction UP 15m|0.30|414|51.9%|8.7%|6.2%|40 / 402|51.9%|1.68|

Base minute precision interval 66.8–73.6%, event precision 31.7–39.8% and event recall 85.7% (77.9–92.7%). ATR range minute precision interval 45.4–51.3%, event precision 29.9–33.7% and event recall 73.8% (68.9–78.8%). Base had 132 distinct false calls and ATR range 492. A dash means undefined precision.

Retain WF01R event groups. For event metrics, suppress subsequent calls through one full target horizon after each retained call. Count each true group once and each retained false alert once. Minute counts are unsuppressed. Regime slices in CAL01/regimes.csv recompute cooldown within each slice and are not additive. CAL01/thresholds.csv contains the full precision/coverage surface. Median lead is time from the first retained successful call to the label's future touch for range/ excursion or endpoint for terminal outcomes. ATR expansion measured three minutes. Base requires the full five minutes. Neither establishes advance detection before movement began.
