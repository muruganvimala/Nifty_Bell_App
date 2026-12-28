# Phase 10 | historical evaluation

**Keep NO_TRADE.** At ten minutes the percentage risk stream flagged 103 of 104 failed breaches, but 437 alerts did not meet the failure target. Only 93 hits preceded the first failure barrier close. Confirmed continuations were descriptive. None preceded the continuation barrier.

## Study design

Read-only NiftyMarketData, July 1–December 24, 2026. Verified 44,310 BEL one-minute candles, 122 sessions, 36 complete, 1,440 missing slots and no duplicates. SQL closes agreed with valid API observations. Phase 7 prefix rules exclude data after the first gap. The first 60 sessions provide the starting history. Expand to 80 and 100, testing the next 20, 20 and 22 respectively (September 24–October 23, October 26–November 23, November 25–December 24). No fitting, selection or optimization. Previously examined data cannot establish prospective utility.

At each horizon, require every subsequent SQL minute through the endpoint in the same session. A move is continuation if the terminal close is at least the target distance past the original level in breach direction, failure if at least that far back inside. Other results are neutral. See [thresholds and states](BEL_V2_Phase10_BreakoutTraps.md). Purge intersecting windows greedily in time order per mode and horizon across both directions, including shared endpoints. Ties use event ID. No labels span folds. All methods use identical event IDs per panel. Some retained breaches may already be beyond the outcome barrier at inception.

Compare frozen breach-time scores with cutoffs ±2 Price, ±2 Technical, ±1 Market, ±1 Regime and ±2 Combined. Positive flags continuation, negative flags failure. AP is stepwise PR-AUC of the signed ranking. Separately count actual lifecycle Risk and Confirmed states observed by the horizon. Their later observations can include the target close itself. They are not equivalent to a breach-time forecast. No ranked AP for binary transitions. No advanced feature group was available.

Lead is first closing barrier time minus signal time, conditional on a terminal hit and strictly positive lead. Equal or later signals get no advance credit. Coverage is alerts / retained events. Favorable and adverse excursions are signed-direction high/low magnitudes from the breach close through the horizon, reversed for failure. They include movement before later confirmations and are not executable returns.

## Emitted percentage trap risk

Minutes | Events | Actual failures | Alerts | Hits | Precision | Recall | Coverage | False/session | Strictly early | Median early lead
---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:
3 | 1,038 | 52 | 498 | 52 | 10.44% | 100% | 47.98% | 7.19 | 37 | 2 min
5 | 972 | 89 | 532 | 89 | 16.73% | 100% | 54.73% | 7.15 | 73 | 3 min
10 | 806 | 104 | 540 | 103 | 19.07% | 99.04% | 67.00% | 7.05 | 93 | 4 min
15 | 664 | 120 | 466 | 118 | 25.32% | 98.33% | 70.18% | 5.61 | 110 | 6 min

Ten-minute percentage risk missed one event by the horizon. Strict advance recall was 93/104 (89.42%), advance precision 93/540 (17.22%). Median issue delay was two minutes. Mean favorable/adverse excursions were 0.180% / 0.108%. Fold hits / alerts were 37/179, 26/182 and 40/179. Up breaches had 58 hits among 294 risks, 54 early. Down breaches had 45 among 246, 39 early. Retained levels included 71 opening, nine previous-session, 382 rolling resistance and 344 rolling support.

## Ten-minute matched percentage panel

806 events, 192 continuations and 104 failures. Columns report precision, recall and AP.

Method | Continuation | Failure
---|---|---
Price | 29.5%, 75.5%, 0.300 | 20.9%, 27.9%, 0.193
Technical | 27.1%, 58.9%, 0.261 | 41.7%, 4.8%, 0.164
Market | 24.2%, 59.9%, 0.245 | 17.8%, 33.7%, 0.149
Regime | 23.8%, 30.2%, 0.239 | 11.5%, 12.5%, 0.123
Combined | 26.6%, 81.8%, 0.292 | 28.0%, 25.0%, 0.217

Combined failure ranking improved over price alone but missed 78 of 104 failures. Technical precision rests on just five hits among 12 signals. Later trap confirmation had 101/369 hits (27.37% precision, 97.12% recall), 71 early. Genuine continuation confirmation had 94/142 hits (66.20%, 48.96%), zero early.

ATR mode had a different population of 869 events. Risk reached 132/135 failures on 609 alerts (21.67% precision, 97.78% recall), 121 early and 7.69 false alerts/session. Its combined breach-time failure score had 25 hits from 112 alerts (AP 0.204). Do not rank thresholds using unlike populations.

## December 24 replay

IST minute ends. These examples survived the ten-minute purge in the indicated mode. A wick breach can close inside the level.

Breach | Mode and frozen level | Breach close → ten-minute close | Observation
---|---|---|---
10:46 | Percent support 420.00 | 419.80 → 419.00 | Retest 10:47, genuine breakdown confirmed 10:51
10:56 | ATR support 419.10 | 419.00 → 420.15 | Bear-trap risk 11:01, confirmation 11:02, failure threshold 11:04
11:44 | Percent support 420.30 | 419.35 → 416.00 | Breakdown confirmed 11:45, barrier already crossed at breach
12:47 | Percent resistance 414.20 | 414.15 → 413.40 | Bull-trap risk 12:47, retest 12:48, confirmation 12:51, failure threshold 12:53
13:23 | Percent resistance 414.10 | 414.15 → 412.55 | Bull-trap risk 13:27, confirmation 13:28, failure threshold 13:30
14:44 | Percent resistance 409.40 | 410.65 → 412.20 | Genuine continuation by outcome, still only a breakout candidate at ten minutes
14:54 | ATR resistance 411.40 | 412.20 → 410.60 | Bull-trap risk 14:56, confirmation 14:57, failure threshold 15:04

Seven truncated HTTP prefixes matched at 10:30, 11:44, 11:55, 13:30, 13:45, 14:39 and 14:54 IST. A false example occurred at 10:36 in ATR mode. A bear trap was confirmed at 10:41 but the ten-minute close of 419.80 continued below 420.30.

## Evidence and reproduction

[1,248 metric rows](BEL_V2_Phase10_Results/metrics.csv) · [purged events including reference sessions](BEL_V2_Phase10_Results/events.csv.gz) · [December 24 including excluded overlaps](BEL_V2_Phase10_Results/dec24.csv). Metrics are fractions, timestamps IST, offsets in minutes. Fold zero in the ledger is reference history only. Do not sum events across horizons or modes.

Use the historical loopback API on 53847 with collection disabled, secure read-only SQL_CONNECTION_STRING and the Python virtual environment. Run python -m src.bel_v2.traps.collect rows.gz followed by python -m src.bel_v2.traps.evaluate rows.gz results with fresh paths.
