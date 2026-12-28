# Phase 11 · Historical coverage and labels

NiftyMarketData, July 1 through December 24 2026. 44,310 validated BEL minutes of 45,750 observed-day slots. 36 complete dates, 86 partial. 38,050 eligible decisions on 121 dates (83.17% of slots). Metadata retains all 45,750 decisions, including 6,050 warm-up and 1,650 invalid-prefix decisions. Counts by IST end hour 10 through 15 were 6,534 / 7,260 / 7,260 / 7,260 / 7,260 / 2,476. No opening predictions can be evaluated. See sessions.csv, coverage.csv and gaps.csv.

R01 has 15,141,236 bytes across features, labels and diagnostics. Separate sources/R01 holds 22,385,716 bytes of hashed API and SQL inputs. This is observed historical storage only. Budget prospective high-frequency archives separately.

|Task|Eligible|Positive|Distinct positive episodes|
|---|---:|---:|---:|
|15m DOWN / SIDEWAYS / UP|36,235|13,715 / 9,841 / 12,679|2,306 / 3,895 / 2,140|
|5m 0.30% fall / rise excursion|37,445|670 / 1,141|267 / 369|
|5m 0.30% range expansion|37,445|3,250|710|
|5m 2 ATR fall / rise excursion|37,445|4,779 / 5,471|1,287 / 1,327|
|5m recovery / base / failure|15,092|191 / 9,214 / 1,449|67 / 444 / 336|
|5m percentage bull / bear traps|977 / 936|74 / 67|74 / 67|
|5m ATR bull / bear traps|1,176 / 1,152|115 / 110|115 / 110|

- labels.parquet has 38,050 rows × 57 nullable targets. Direction uses terminal close with an inclusive ±0.05% neutral band, encoded −1/0/+1. Count contiguous class runs. Phase 8 targets use 1/3/5/10 minutes, 0.30% or twice prior ATR, terminal, excursion, first passage and future range. Same-bar ambiguous first hits are missing. Count touching positive windows once per definition.
- recovery.parquet has 59,748 episode-minute-horizon rows. Phase 9 window uses active nonfailed episodes, terminal +0.30%, base range ≤2.5 prior ATR with low ≥ floor minus 0.25 ATR, failure below that floor barrier. Distinct counts use event IDs and can overlap by task.
- traps.parquet has 16,788 breach-horizon rows, 13,738 retained by Phase 10 non-overlap selection (purgedSample true). Table above is before purging. Terminal failure across the frozen barrier after an upward/downward breach labels bull/bear traps. Do not pool modes as independent events. Both event tables use 3/5/10/15 minutes and maturityUtc. Join by decisionUtc with horizon, mode and event identity where applicable.
- prevalence.csv reports every target, denominator, rate, distinct count and share of eligible feature rows. Censored windows do not count as negatives. Outcomes require uninterrupted eligible rows within a single session.
