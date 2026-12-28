# Phase 12 · Recommendation

**NO_TRADE · DATA_COLLECTION_REQUIRED.** The experiments are verified offline. There is no qualified trading signal. The research ranking screen flagged 28 of 69 definitions for further review. This required >1.10 times training-prior average precision and better Brier in each of three research folds. It does not require adequate alerts, independent replication or profitability. No winner was promoted.

## What the last 22 research sessions showed

- Direction CatBoost scored 38.51% accuracy and 34.29% balanced accuracy. It picked DOWN on 6,336 of 6,700 decisions and recalled only 5.32% of UP and 1.81% of SIDEWAYS. The modest matched improvement over the frozen model does not resolve this bias.
- Five-minute 0.30% fall and rise excursion nominees had AP 0.0756 and 0.0814 against 0.0201 and 0.0431 prevalence. Neither issued a warning at 0.50. The class-weighted fall alternative made 2,503 calls on 6,920 rows. Keep rank improvement separate from usable warning precision.
- Base formation had 66.58% minute precision and 89.52% recall. It alerted on 2,400 of 2,916 rows. It detected 80/84 distinct positive episodes, with event precision 33.47% (session-bootstrap interval 31.27–35.65%), recall 95.24% (89.53–100%) and 7.23 false alerts per eligible date. Frequent base labels do not demonstrate profitable reversals.
- Five-minute 2 ATR range expansion had AP 0.539 against 0.440 prevalence. It detected 167/309 events. Event precision 41.85% (38.59–46.11%), recall 54.05% (45.56–61.97%), 10.55 false alerts per date. Median first future threshold touch was four minutes from the first successful anchor. This predicts range, not direction.
- Recovery, failed recovery and the bear ATR trap nominees made no five-minute calls. The bull ATR trap nominee's one call missed. The three-minute percentage bull-trap cohort contained just three positives among 191 observations. VWAP slope is computed from completed bars and is not a future outcome. Treat the high single-feature association as unstable. Investigate session and price-level drift, especially absolute open prices and ATR, before any reuse.

## Gate for later work

Retain the frozen hashes and unaltered decisions. Prioritize range expansion and base formation for **prospective research**, with a separate review of the false-alarm burden and category imbalance. Reserve new dates before looking at outcomes. Obtain approval for historical repairs or prospective data collection separately. Require measured live timing, full-session coverage and genuine depth/derivative data before advanced experiments. No activation, automatic trading, calibration, threshold adjustment or Phase 13 execution.

See [training](BEL_V2_Phase12_Training.md), [comparison](BEL_V2_Phase12_ModelComparison.md), [all nominees and hashes](BEL_V2_Phase12_screened.csv) and [ablation results](BEL_V2_Phase12_ablation.csv).
