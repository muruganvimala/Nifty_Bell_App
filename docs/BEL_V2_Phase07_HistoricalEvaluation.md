# BEL regime replay | R01 | 28 December 2026

**Keep the filter disabled.** These sessions have been studied before. All outcomes are retrospective, with overlapping windows and no independent final holdout.

## Coverage and chronology

Read-only NiftyMarketData, 1 July through 24 December 2026. BEL had 44,310 valid one-minute rows across 122 observed sessions, 36 complete, 1,440 missing slots relative to 375 per observed day and zero duplicate starts. This measure cannot detect entirely absent sessions. Five-minute counts included 8,967 BEL, 8,990 validated NIFTY (four unknown excluded), 8,987 BANKNIFTY and 9,095 PSE. Defence and real advanced archives were unavailable.

Use only the contiguous valid opening prefix. After warm-up and trend confirmation, 37,914 minutes from 121 sessions remained. The SQL and API closes were checked for agreement. The digest of the assembled research frame serialized by pandas to CSV is `25c824f696f7f5e01af59f2afa22fe5a807a69c227afde8c839bbac9ef84e3c3` (SHA-256).

Training through | Training rows | Evaluation dates inclusive | Minutes
---|---:|---|---:
2026-09-23 | 18550 | 2026-09-24 to 2026-10-23 | 6179
2026-10-23 | 24729 | 2026-10-26 to 2026-11-23 | 6178
2026-11-23 | 30907 | 2026-11-25 to 2026-12-24 | 7007

The 62 evaluation sessions supplied 19,364 classifications and 19,054 mature five-minute outcomes. Labels require five subsequent consecutive observations in the same session. No missing outcomes were counted as negatives.

## Frozen five-minute model comparison

Use the same 1,267 complete windows over 25 sessions after the previous validation cutoff of 18 November. Align the regime to the five-minute bar **end**. Use the existing 15-minute direction labels (±0.05%) and future-low fall criterion (0.30% decline). The research variant maps a direction opposed by trend to SIDEWAYS and retains risk alerts at 0.50 only during downtrends.

Variant | Direction accuracy | Alerts | True / actual falls | False alerts | Precision | Recall
---|---:|---:|---:|---:|---:|---:
Frozen | 35.60% | 565 | 60 / 104 | 505 | 10.62% | 57.69%
With trend check | 33.78% | 185 | 22 / 104 | 163 | 11.89% | 21.15%

The precision gain cost 38 detected falls and 1.82 percentage points of direction accuracy. No change to existing decisions or NO_TRADE. These model labels differ from the five-minute research outcomes below.

## 24 December replay

375 regular minutes. Truncated API results matched the full-day prefixes exactly at 10:20, 11:30, 14:00 and 15:05 IST. For example, use GET /api/bel/v2/regime/history?asOfUtc=2026-12-24T08:30:00Z for 14:00 IST.

IST | Confirmed observations
---|---
10:08 | Sideways, low volatility
10:20 | Weak downtrend, normal volatility
10:24 | Post-fall consolidation
10:32 | Strong downtrend, low volatility, post-fall consolidation
11:05 | Sideways, extreme volatility, market shock
11:53 | Strong downtrend, extreme volatility, market shock
12:08 | Strong downtrend, normal volatility, recovery candidate
13:24 to 13:26 | Sideways to weak uptrend with high volatility and recovery evidence
14:00 | Strong downtrend, normal volatility, confirmed recovery candidate while a new consolidation candidate awaits persistence

## Out-of-fold distributions

All returns and rates below are percentages. Duration counts contiguous minutes including censored runs. Prior R5 and NATR are mean observed descriptors. Forward statistics use close-to-close returns after five minutes. Fall and rise mean strictly beyond ±0.30%. False break means return to or through the breached prior level by minute five, conditional on a current close outside the prior range. Recovery means at least +0.15% conditional on drawdown of at least 0.30%. Parentheses give conditional sample counts. A dash means no trials. UNKNOWN can occur in one dimension with another confirmed.

### trend

State | Minutes | Share | Run mean / median | Prior R5 | NATR | Outcomes | Forward mean / SD | P10 / median / P90 | Fall | Rise | False break (n) | Recovery (n)
---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:
SIDEWAYS | 8823 | 45.564 | 12.62 / 9 | -0.001 | 0.089 | 8658 | 0.001 / 0.116 | -0.130 / 0.000 / 0.140 | 0.855 | 1.282 | 39.289 (1069) | 11.230 (1870)
STRONG_DOWNTREND | 3023 | 15.611 | 17.68 / 12 | -0.045 | 0.088 | 2992 | -0.003 / 0.128 | -0.147 / -0.012 / 0.143 | 1.237 | 1.504 | 35.068 (365) | 10.447 (1656)
STRONG_UPTREND | 2830 | 14.615 | 15.64 / 12 | 0.046 | 0.100 | 2775 | -0.005 / 0.136 | -0.163 / 0.000 / 0.157 | 1.622 | 2.234 | 43.312 (314) | 13.876 (209)
WEAK_DOWNTREND | 2382 | 12.301 | 7.76 / 6 | -0.059 | 0.093 | 2345 | 0.003 / 0.124 | -0.132 / 0.000 / 0.141 | 1.151 | 1.450 | 41.118 (304) | 11.181 (1422)
WEAK_UPTREND | 2306 | 11.909 | 7.69 / 6 | 0.066 | 0.093 | 2284 | 0.000 / 0.125 | -0.139 / -0.012 / 0.156 | 0.613 | 2.277 | 36.502 (263) | 14.400 (125)

### volatility

State | Minutes | Share | Run mean / median | Prior R5 | NATR | Outcomes | Forward mean / SD | P10 / median / P90 | Fall | Rise | False break (n) | Recovery (n)
---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:
EXTREME_VOLATILITY | 1143 | 5.903 | 3.78 / 3 | 0.023 | 0.100 | 1062 | -0.006 / 0.128 | -0.162 / -0.012 / 0.152 | 1.318 | 2.166 | 38.608 (158) | 12.634 (372)
HIGH_VOLATILITY | 2615 | 13.504 | 4.52 / 4 | -0.001 | 0.097 | 2572 | -0.007 / 0.127 | -0.148 / -0.012 / 0.139 | 1.400 | 1.555 | 38.934 (244) | 8.439 (948)
LOW_VOLATILITY | 8295 | 42.837 | 13.36 / 10 | -0.005 | 0.089 | 8221 | 0.002 / 0.122 | -0.136 / 0.000 / 0.150 | 0.973 | 1.545 | 39.296 (1079) | 12.114 (1973)
NORMAL_VOLATILITY | 7309 | 37.745 | 7.57 / 6 | 0.002 | 0.091 | 7197 | 0.000 / 0.122 | -0.134 / 0.000 / 0.140 | 0.931 | 1.584 | 38.969 (834) | 11.217 (1988)
UNKNOWN | 2 | 0.010 | 1.00 / 1 | -0.029 | 0.154 | 2 | -0.028 / 0.207 | -0.145 / -0.028 / 0.089 | 0.000 | 0.000 | — (0) | 0.000 (1)

### structure

State | Minutes | Share | Run mean / median | Prior R5 | NATR | Outcomes | Forward mean / SD | P10 / median / P90 | Fall | Rise | False break (n) | Recovery (n)
---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:
BREAKDOWN_CANDIDATE | 175 | 0.904 | 2.33 / 2 | -0.213 | 0.093 | 172 | 0.004 / 0.127 | -0.184 / 0.000 / 0.179 | 0.000 | 1.163 | 38.298 (94) | 13.178 (129)
BREAKOUT_CANDIDATE | 192 | 0.992 | 2.21 / 2 | 0.260 | 0.103 | 190 | -0.040 / 0.148 | -0.204 / -0.037 / 0.125 | 5.263 | 2.632 | 42.609 (115) | 0.000 (2)
MARKET_SHOCK | 191 | 0.986 | 1.84 / 2 | 0.125 | 0.108 | 186 | -0.009 / 0.144 | -0.159 / 0.000 / 0.156 | 3.763 | 2.688 | 37.500 (40) | 7.813 (64)
POST_FALL_CONSOLIDATION | 2936 | 15.162 | 5.96 / 5 | -0.036 | 0.102 | 2903 | 0.003 / 0.134 | -0.152 / 0.000 / 0.158 | 1.722 | 1.653 | 40.656 (305) | 11.292 (2710)
RANGE_COMPRESSION | 5815 | 30.030 | 6.47 / 5 | -0.004 | 0.082 | 5757 | 0.001 / 0.114 | -0.123 / 0.000 / 0.138 | 0.677 | 1.164 | 39.198 (648) | 5.882 (187)
RECOVERY_CANDIDATE | 971 | 5.014 | 3.87 / 3 | 0.135 | 0.116 | 950 | -0.013 / 0.136 | -0.178 / -0.013 / 0.150 | 1.895 | 1.895 | 48.980 (147) | 9.745 (862)
TREND_CONTINUATION | 1636 | 8.449 | 2.51 / 2 | 0.016 | 0.094 | 1614 | -0.000 / 0.132 | -0.147 / -0.012 / 0.152 | 0.805 | 2.169 | 34.300 (207) | 11.667 (420)
UNKNOWN | 7448 | 38.463 | 5.62 / 4 | -0.009 | 0.090 | 7282 | -0.000 / 0.119 | -0.132 / 0.000 / 0.139 | 0.824 | 1.703 | 37.418 (759) | 12.885 (908)

### KMeans

State | Minutes | Share | Run mean / median | Prior R5 | NATR | Outcomes | Forward mean / SD | P10 / median / P90 | Fall | Rise | False break (n) | Recovery (n)
---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:
V1 | 4921 | 25.413 | 5.73 / 2 | -0.024 | 0.069 | 4840 | -0.001 / 0.097 | -0.109 / 0.000 / 0.112 | 0.310 | 0.702 | 37.709 (358) | 3.518 (199)
V2 | 5995 | 30.960 | 3.81 / 2 | 0.044 | 0.085 | 5881 | -0.001 / 0.113 | -0.125 / 0.000 / 0.132 | 0.595 | 1.207 | 42.553 (517) | 7.367 (733)
V3 | 5243 | 27.076 | 4.08 / 2 | -0.097 | 0.102 | 5158 | 0.004 / 0.136 | -0.147 / 0.000 / 0.161 | 1.609 | 1.881 | 38.426 (877) | 12.030 (3458)
V4 | 3205 | 16.551 | 5.01 / 2 | 0.112 | 0.119 | 3175 | -0.006 / 0.152 | -0.191 / -0.013 / 0.190 | 2.016 | 3.213 | 37.833 (563) | 12.556 (892)

### GMM

State | Minutes | Share | Run mean / median | Prior R5 | NATR | Outcomes | Forward mean / SD | P10 / median / P90 | Fall | Rise | False break (n) | Recovery (n)
---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:
V1 | 2781 | 14.362 | 5.62 / 3 | -0.005 | 0.065 | 2730 | -0.004 / 0.093 | -0.107 / -0.012 / 0.107 | 0.293 | 0.549 | 45.255 (137) | 0.000 (16)
V2 | 5236 | 27.040 | 4.02 / 2 | -0.004 | 0.081 | 5144 | 0.002 / 0.111 | -0.119 / 0.000 / 0.132 | 0.505 | 1.069 | 36.842 (608) | 8.404 (940)
V3 | 5830 | 30.107 | 3.85 / 2 | -0.000 | 0.088 | 5740 | -0.001 / 0.116 | -0.133 / 0.000 / 0.137 | 0.923 | 1.254 | 38.346 (665) | 8.207 (1584)
V4 | 5517 | 28.491 | 6.18 / 2 | 0.007 | 0.117 | 5440 | -0.001 / 0.151 | -0.178 / 0.000 / 0.184 | 2.022 | 2.978 | 40.221 (905) | 13.858 (2742)

### HMM

State | Minutes | Share | Run mean / median | Prior R5 | NATR | Outcomes | Forward mean / SD | P10 / median / P90 | Fall | Rise | False break (n) | Recovery (n)
---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:
V1 | 2671 | 13.794 | 7.70 / 4 | -0.006 | 0.065 | 2617 | -0.004 / 0.092 | -0.107 / -0.012 / 0.106 | 0.306 | 0.573 | 44.578 (166) | 0.000 (13)
V2 | 7083 | 36.578 | 6.73 / 4 | -0.006 | 0.080 | 6978 | 0.000 / 0.108 | -0.119 / 0.000 / 0.128 | 0.530 | 0.917 | 41.623 (567) | 6.312 (1204)
V3 | 3725 | 19.237 | 2.84 / 1 | 0.005 | 0.091 | 3656 | 0.002 / 0.122 | -0.131 / 0.000 / 0.146 | 1.067 | 1.477 | 33.766 (693) | 9.845 (1158)
V4 | 5885 | 30.391 | 8.52 / 3 | 0.006 | 0.116 | 5803 | -0.001 / 0.150 | -0.178 / 0.000 / 0.180 | 1.947 | 2.947 | 40.607 (889) | 13.725 (2907)

## State changes by session

Counts include changes into or out of UNKNOWN within a continuous sequence. The transition event stream omits resets and first confirmations.

Date | Trend | Volatility | Structure | K-Means | GMM | HMM
---|---:|---:|---:|---:|---:|---:
2026-09-24 | 22 | 47 | 69 | 63 | 83 | 73
2026-09-25 | 17 | 36 | 58 | 69 | 69 | 57
2026-09-28 | 26 | 39 | 58 | 85 | 65 | 57
2026-09-29 | 17 | 34 | 51 | 69 | 83 | 69
2026-09-30 | 23 | 38 | 59 | 70 | 72 | 59
2026-10-01 | 30 | 43 | 69 | 72 | 61 | 41
2026-10-05 | 33 | 34 | 60 | 72 | 70 | 52
2026-10-06 | 32 | 43 | 65 | 106 | 79 | 65
2026-10-07 | 24 | 39 | 52 | 68 | 66 | 51
2026-10-08 | 24 | 39 | 60 | 40 | 81 | 67
2026-10-09 | 23 | 30 | 56 | 69 | 68 | 58
2026-10-12 | 31 | 30 | 57 | 58 | 55 | 45
2026-10-13 | 25 | 39 | 62 | 59 | 75 | 65
2026-10-14 | 26 | 33 | 64 | 84 | 62 | 50
2026-10-15 | 26 | 49 | 66 | 66 | 66 | 55
2026-10-16 | 32 | 42 | 56 | 64 | 75 | 64
2026-10-19 | 23 | 40 | 56 | 90 | 66 | 49
2026-10-21 | 20 | 38 | 51 | 65 | 82 | 68
2026-10-22 | 34 | 32 | 70 | 76 | 69 | 51
2026-10-23 | 29 | 43 | 60 | 62 | 36 | 24
2026-10-26 | 25 | 27 | 67 | 66 | 72 | 53
2026-10-27 | 28 | 35 | 75 | 65 | 52 | 38
2026-10-28 | 26 | 32 | 61 | 89 | 66 | 59
2026-10-29 | 29 | 37 | 62 | 100 | 78 | 61
2026-10-30 | 22 | 44 | 84 | 89 | 61 | 47
2026-11-02 | 29 | 36 | 66 | 76 | 57 | 51
2026-11-03 | 31 | 38 | 63 | 67 | 71 | 58
2026-11-04 | 20 | 37 | 70 | 48 | 57 | 44
2026-11-05 | 26 | 39 | 53 | 64 | 53 | 45
2026-11-06 | 23 | 40 | 61 | 70 | 43 | 36
2026-11-09 | 28 | 42 | 48 | 91 | 82 | 70
2026-11-11 | 25 | 41 | 52 | 71 | 75 | 72
2026-11-12 | 24 | 35 | 62 | 83 | 71 | 63
2026-11-13 | 13 | 36 | 64 | 67 | 91 | 66
2026-11-16 | 27 | 46 | 55 | 65 | 56 | 38
2026-11-17 | 28 | 37 | 57 | 61 | 71 | 62
2026-11-18 | 24 | 33 | 57 | 96 | 71 | 57
2026-11-19 | 27 | 40 | 48 | 51 | 43 | 30
2026-11-20 | 18 | 42 | 47 | 67 | 48 | 42
2026-11-23 | 19 | 47 | 51 | 69 | 58 | 54
2026-11-25 | 30 | 39 | 76 | 48 | 78 | 65
2026-11-26 | 28 | 41 | 64 | 63 | 54 | 52
2026-11-27 | 32 | 38 | 65 | 52 | 72 | 43
2026-11-30 | 36 | 45 | 75 | 69 | 49 | 43
2026-12-01 | 30 | 36 | 65 | 62 | 58 | 47
2026-12-02 | 31 | 41 | 71 | 78 | 74 | 66
2026-12-03 | 25 | 40 | 71 | 79 | 54 | 49
2026-12-04 | 30 | 36 | 55 | 73 | 56 | 35
2026-12-07 | 28 | 45 | 62 | 49 | 77 | 56
2026-12-08 | 25 | 50 | 70 | 63 | 73 | 51
2026-12-09 | 30 | 40 | 71 | 76 | 65 | 52
2026-12-10 | 26 | 44 | 66 | 49 | 58 | 55
2026-12-11 | 30 | 38 | 48 | 56 | 66 | 49
2026-12-14 | 27 | 41 | 77 | 87 | 84 | 71
2026-12-15 | 25 | 40 | 61 | 74 | 77 | 71
2026-12-16 | 21 | 41 | 61 | 72 | 75 | 56
2026-12-17 | 23 | 36 | 61 | 91 | 67 | 49
2026-12-18 | 20 | 38 | 57 | 60 | 83 | 63
2026-12-21 | 20 | 24 | 51 | 65 | 58 | 38
2026-12-22 | 29 | 43 | 60 | 60 | 70 | 51
2026-12-23 | 23 | 38 | 59 | 73 | 80 | 64
2026-12-24 | 18 | 40 | 76 | 36 | 55 | 48
