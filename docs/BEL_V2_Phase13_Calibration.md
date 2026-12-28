# Phase 13 · Probability calibration

2026-12-28 IST · OFFLINE_VERIFIED · Research only. See [thresholds](BEL_V2_Phase13_Thresholds.md) and [qualification](BEL_V2_Phase13_Qualification.md).

## Lineage and chronology

Verified R01 (38,050 rows, ordered BEL-FEATURES-1 schema), WF01R (4,974 members including 4,299 model bundles) and the two fold-3 hashes in each plan. No model refits. Use Python project models/bel_v2_experiments/CAL01. Manifest digests:

- R01 b1fd9aa4cae3f322a314572f4d49cced22aa7f0cd29d095cf5faf780e2663ede
- WF01R d3a8fb93b92f1336e487fe1717d31db11968d0a9918c0d2f66c20353a7881737
- CAL01 4abae9b5fb33cbe5de31e5288691bfd9f3c425c522deda11009dc266e192de2e

Use the same two preselected estimator families on every target, reduced C Logistic Regression and CatBoost. This bounded comparison covers both priority nominees and avoids choosing model families on current evaluation scores. Fold 1 (Sep 24–Oct 23, 20 dates) fits calibration. Fold 2 (Oct 26–Nov 23, 20) selects the model and method by Brier, breaking ties with log loss, then the selective rule. Fold 3 (Nov 25–Dec 24, 22) measures locked choices. Existing folds use expanding base model fits and a one-session embargo. Calibration transfers across sequential fits of the same family. Estimates can drift between vintages. Each task has its own eligible cohort. All dates have previously been examined.

The build checks unique chronological OOF timestamps, dataset membership, split bounds and strict outcome maturity before the next fold. Session completeness limitations remain as described in [Phase 11](BEL_V2_Phase11_Coverage.md). Early-window and closing gaps remain excluded. No historical arrival-time log exists.

## Comparisons

Fit sigmoid to clipped log odds with positive slope, temperature to minimize multiclass negative log likelihood with log T bounded to ±2, and monotone isotonic regression with clipped endpoints. Direction uses normalized one-vs-rest maps or joint softmax. Retain raw when evidence is insufficient. Minimum 100 rows, 10 dates and 10 groups per class for temperature/sigmoid. Isotonic requires at least 400 rows and 40 groups per class. Skip degenerate mappings. No resampling or probability floor to force a positive call. Clipping is for numerical stability of logs.

Fold-3 changes against each method's matched raw target and family, lower is better. Metrics use equal weight per target-family pair.

|Method|Eligible pairs|Brier change|Log loss change|ECE change|
|---|---:|---:|---:|---:|
|Raw|138|0|0|0|
|Sigmoid|125|+0.000352|−0.000420|+0.003176|
|Temperature|132|+0.000414|+0.003290|+0.008093|
|Isotonic|86|+0.001334|+0.087471|+0.008827|

The 69 selected methods comprised 32 raw, 22 sigmoid, 8 temperature and 7 isotonic. Direction contributes three class decisions but one shared calibration. Selected versus corresponding raw mean Brier 0.106788 vs 0.107348, log loss 0.358503 vs 0.341401 and ECE 0.027019 vs 0.028894. Brier improved on 25 tasks. Small average improvements coexist with worse tail errors. Do not apply calibration globally.

|5m target|Method|Raw → selected Brier|Raw → selected ECE|
|---|---|---|---|
|Base|Temperature|0.21300 → 0.21290|0.03196 → 0.02412|
|ATR range expansion|Temperature|0.24284 → 0.23920|0.05281 → 0.00646|
|Fall excursion 0.30%|Temperature|0.01938 → 0.01955|0.00507 → 0.01473|
|Rise excursion 0.30%|Sigmoid|0.04149 → 0.04118|0.02110 → 0.01912|
|Failed recovery|Isotonic|0.07834 → 0.07902|0.00880 → 0.01919|

Binary Brier uses positive-class error. Direction sums class squared errors. ECE uses ten equal-width bins weighted by occupancy, macro averaged across direction classes. CAL01/calibration.csv gives every comparison, reliability.csv gives the underlying count, mean prediction and empirical rate per populated bucket. See [selected methods](BEL_V2_Phase13_Methods.csv).

Reproduce with the Phase 12 Python dependencies from the Python root using python -m src.bel_v2.calibration.run in a clean output workspace. The script refuses to overwrite CAL01. Changes to a new release require fresh hash pins and review.
