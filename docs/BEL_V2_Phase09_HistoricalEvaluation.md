# Phase 9 | recovery evaluation

**Research only. Keep NO_TRADE.** The default warning preceded the first December 24 afternoon rebound. Across 62 sessions, the ten-minute rule had five hits and 153 false alerts. Evidence does not qualify a filter or prediction model.

## Study design

The audited July 1–December 24 SQL sample had 44,310 BEL minutes over 122 observed sessions. Of these, 36 were complete with 1,440 absent slots in total and no duplicate starts. Expand history through the first 60, 80 and 100 sessions and evaluate the next 20, 20 and 22 respectively (September 24–October 23, October 26–November 23, November 25–December 24). Rules are frozen and require no fitting. Session boundaries purge overlapping forward windows. Previously inspected sessions are research data.

A distinct event is one tracked decline. Use only valid decisions before failure and with h complete subsequent SQL minutes in the same session. A tracker reset cannot censor subsequent price outcomes. All six recovery methods share the same origins, episode counts and positives within each mode, fold and horizon. Each method gets one attempt per event at its first qualifying decision. A positive episode has at least one eligible positive window. A hit requires the method's own first alert to satisfy the target. Precision = hits / alerts. Recall = hits / positive episodes. False alerts per session use all test days, including days without signals.

- Recovery means terminal close at least 0.30% above decision close. Earliest crossing is the earliest qualifying member's first threshold hit. Estimated onset starts the last uninterrupted rising-close leg into that crossing. A strictly early hit must meet its own terminal target and occur before onset. Late counts include alerts at or after onset in positive episodes. An earlier alert can still miss its own horizon.
- Base means future high-low span ≤2.5 prior ATR with low no more than 0.25 prior ATR below the current floor. Use first BASE_FORMING detection. Failure is conditional on a previous or current recovery warning or confirmation. Use first continued-selling evidence before invalidation to forecast a terminal close more than 0.25 prior ATR below the known floor. The ex-post labels differ from live state transitions.
- Duration measures onset to crossing. Latency measures decline detection to alert. Lead measures alert to onset or crossing among early hits. Rebound is gain from the running floor at alert. Return is subsequent close change. MFE and MAE are positive magnitudes of best high and worst low excursions from alert price, floored at zero. No fills, profit or costs are assumed.

## Default Either mode, emitted alerts

Horizon | Episodes | Positive | Alerts | Hits | Precision | Recall | False/day | Strictly early | Median early lead
---|---:|---:|---:|---:|---:|---:|---:|---:|---:
3 min | 264 | 33 | 160 | 1 | 0.63% | 3.03% | 2.56 | 1 | 1 min
5 min | 262 | 41 | 159 | 5 | 3.14% | 12.20% | 2.48 | 2 | 2.5 min
10 min | 259 | 59 | 158 | 5 | 3.16% | 8.47% | 2.47 | 4 | 2 min
15 min | 257 | 82 | 155 | 11 | 7.10% | 13.41% | 2.32 | 9 | 8 min

Median latency was seven minutes at each horizon. At ten minutes, median duration was two minutes and early hits led crossing by a median four minutes. Mean rebound at issue was 0.143%, subsequent mean favorable excursion 0.140% and adverse excursion 0.111%. Fold hits were 1/48, 1/49 and 3/61 alerts. The higher 15-minute hit rate also has higher target prevalence. No threshold was selected from these results.

## Matched ten-minute comparison

All rows have 7,710 eligible decisions from 259 episodes, including 59 positive episodes. Technical, Market and Regime each add their named requirement to Price. Combined is the raw conjunction. Emitted adds lifecycle checks and persistence.

Method | Alerts | Hits | Precision | Recall | Early hits | False/day
---|---:|---:|---:|---:|---:|---:
Price | 258 | 12 | 4.65% | 20.34% | 10 | 3.97
Technical | 232 | 8 | 3.45% | 13.56% | 6 | 3.61
Market | 215 | 7 | 3.26% | 11.86% | 6 | 3.35
Regime | 129 | 7 | 5.43% | 11.86% | 2 | 1.97
Combined | 231 | 6 | 2.60% | 10.17% | 6 | 3.63
Emitted | 158 | 5 | 3.16% | 8.47% | 4 | 2.47

At ten minutes, the percentage-only study produced 1 hit in 47 alerts across 82 eligible episodes. ATR-only produced 5 in 158 across 259, matching Either counts. These eligibility populations differ. Base formation had 71 hits from 258 alerts (27.52% precision, 38.80% recall). Conditional failure risk had 15 from 70 (21.43% precision, 18.07% recall). Historical OBI, OFI, liquidity and derivatives were unavailable.

## 24 December 2026 | IST

The ATR branch started the episode at 14:13 after a 0.256% decline (3.22 ATR). The percentage-only rule did not qualify at warning time. The first base formed at 14:18 and confirmed at 14:19. A later base reconfirmed at 14:25. The running floor reached 408.50.

- **14:39–14:45.** Price rose from 409.25 to 410.60. At 14:35, price 409.10, the engine warned on a higher low, repeated tests, compression, RSI and EMA recovery and broad-market confirmation. The ten-minute gain was 0.367%. This precedes estimated onset at 14:43 by eight minutes and the 14:44 crossing by nine. Phase 8 detected the move at 14:44. Phase 9 confirmed at 14:45. The alert preceded the sharp leg but some recovery from the low had already occurred.
- **14:49–14:54.** Price rose from 410.55 to 412.20. The same recovery was already confirmed. There was no independent second warning, so no second advance success. Phase 8 detected this leg at 14:54.

Truncated histories matched full prefixes at 14:39, 14:44, 14:49 and 14:54 across all three modes. These are close-time proxies, not measured live lead.

## Detailed results and reproduction

[384 metric rows](BEL_V2_Phase09_Results/metrics.csv) · [18,690 episode comparisons](BEL_V2_Phase09_Results/episodes.csv.gz) · [December 24 decisions](BEL_V2_Phase09_Results/dec24.csv). Ratios are fractions. Episode rows repeat across methods and horizons and must not be summed as unique declines.

With the Python virtual environment, read-only SQL_CONNECTION_STRING and Historical API on loopback port 53847, use fresh output paths. Run python -m src.bel_v2.recovery.collect observations.gz followed by python -m src.bel_v2.recovery.evaluate observations.gz results. The collector checks the fixed study population and compares OHLC evidence with SQL. No provider is needed.
