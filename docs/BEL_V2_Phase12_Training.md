# BEL V2 Phase 12 · R01 experimental training

2026-12-28 IST · Offline research only. [Comparison](BEL_V2_Phase12_ModelComparison.md) · [Recommendation](BEL_V2_Phase12_Recommendation.md)

## Provenance and eligibility

The Python project contains src/bel_v2/experiments and the authoritative release models/bel_v2_experiments/WF01R. R01 manifest SHA-256 b1fd9aa4cae3f322a314572f4d49cced22aa7f0cd29d095cf5faf780e2663ede pins the release and archived inputs. audit.py checked both inventories and rebuilt the complete feature matrix, clocks, all outcomes, sessions, gap and prevalence tables in temporary storage. Exact equality passed. The independent checks cover 38 numeric columns. More complex state features reuse the source calculations. See [timing constraints](BEL_V2_Phase11_Leakage.md).

WF01R supersedes the initial WF01 scoring pass, which skipped binary rule columns before the probability columns. The corrected pass copied the identical model bundles and fold outputs, scored all 69 rule baselines and checked that all nominations and hashes remained identical. Count each fit once. Release manifest SHA-256 d3a8fb93b92f1336e487fe1717d31db11968d0a9918c0d2f66c20353a7881737 covers 4,974 verified members. All 69 nominees passed the separate offline scoring check, maximum probability difference 5.96e-8.

Of 4,299 saved fold models, 3,057 use LightGBM and 414 each use Logistic Regression, CatBoost and XGBoost. Python passed 466 tests plus 163 subtests. The .NET Release build had no warnings or errors and all 293 tests passed. LightGBM 4.7 issued a Python deprecation warning for the early-stopping eval_set argument. No fitting failure occurred. All 367 pre-existing data and model hashes matched. No database or API changes.

Only historical completion-clock proxies are available. No first-arrival or revision history exists. July 1 lacked 250 bars. Another 85 dates each lacked 14 late slots. Of 45,750 possible slots over 122 observed dates, 38,050 survived warm-up and uninterrupted prefix checks. Only 36 dates were complete. Missing late windows and the omitted opening 50 minutes bias estimates away from the close and open. Dates absent entirely are outside these counts. All available sessions have been inspected. No fresh holdout, authenticated call, gap fill or measured depth substitute.

|Fold|Raw train / validation dates|Usable train / after embargo|Validation range|Feature rows before embargo / validation|
|---|---|---|---|---|
|1|60 / 20|59 / 58|Sep 24 – Oct 23|18,620 / 6,200|
|2|80 / 20|79 / 78|Oct 26 – Nov 23|24,820 / 6,200|
|3|100 / 22|99 / 98|Nov 25 – Dec 24|31,020 / 7,030|

One full training session is embargoed. Every outcome must mature inside its uninterrupted same-day prefix. IDs cannot straddle a split. Trap samples use the Phase 10 purge flag. Within-fold repeated minute anchors remain available for minute metrics. Event weighting and separate event metrics address dependence. Do not treat repeated minutes as independent events.

## Targets and comparisons

- 15-minute direction maps DOWN / SIDEWAYS / UP to 0 / 1 / 2 with a ±0.05% neutral band.
- For each of 3, 5, 10 and 15 minutes, separate terminal-close and excursion fall/rise labels, plus range expansion, use either 0.30% or 2 prior ATR. The 15-minute variants extend the same Phase 8 generator in memory. Matched R01 columns must agree exactly. Recovery, base and failure use active episode outcomes. Bull and bear traps use separate ATR and percentage breach cohorts. See [label definitions](BEL_V2_Phase11_Coverage.md). No ID, maturity or future crossing field enters the predictor matrix.
- Training priors and deterministic rules use recent five-minute return for direction, existing warning scores ≥5 for moves, expansion ≥1.5, signed r3 for recovery/failure, compression <2 for base, or close position relative to midpoint for traps. Rule scores are hard labels, not probability estimates. Their proper scores are only diagnostics.
- A/B/C/F full and reduced are compared with LightGBM. F includes observed diagnostics. No D/E or absent defence series. Four algorithms compare on C and Cr. Additional Cr variants remove one group each, use inverse-frequency class weights, inverse episode counts or nested stopping. Repeated equivalent designs reuse the first prediction. Feature drops are recomputed for each training population after embargo, independent of validation. No fitting on full-history summaries.
- Numeric inputs use training mean and standard deviation. Optional missing values use a zero standardized coordinate and an explicit missing flag. No raw market observations are filled. Training-only one-hot categories use all-zero coordinates for unseen validation levels. The offline loader is stricter and rejects unknown levels. Constant, ≥99% mode and later absolute correlations ≥0.95 removed in reduced variants. Ordered dictionaries are in each models.json and transformations in bundles.
- Fixed seed 29, one estimator thread, depth 3, 32 trees, learning rate 0.08, L2 4, logistic C 0.1. A second LightGBM setting uses L2 12 with at most 64 rounds, patience 6, last eight eligible training sessions as internal validation, one additional session embargo. The selected iteration count is refitted within outer training. This is a bounded comparison, not external optimization.
- Each algorithm's best early OOF AP lift is eligible for an equal mean only when both earlier folds exceed 1.10× prior AP and improve Brier. Evaluate such blends on fold 3 only. No stacking fit. No calibrated threshold selection. All candidates remain disabled.

## Reproduction

Use Python 3.12 with existing project dependencies. The run used isolated additional XGBoost and CatBoost packages under TEMP without replacing the application's environment. From the Python root with a dedicated research environment use a **new** run ID:

```powershell
python -m pip install -r src/bel_v2/experiments/requirements.txt
$env:OMP_NUM_THREADS='1'
$env:OPENBLAS_NUM_THREADS='1'
$env:MKL_NUM_THREADS='1'
python -m src.bel_v2.experiments.audit
python -m src.bel_v2.experiments.train WF02
python -m src.bel_v2.experiments.compare WF02
python -m src.bel_v2.experiments.report WF02
```

WF02 is illustrative only. Training refuses an existing directory. Per-target oof files include actual class probabilities, labels, folds and grouping fields. Each saved fold bundle was reloaded and compared at absolute tolerance 1e-12. Determinism refers to predictions, not serialized byte identity across runs. Release hashes pin this specific run.

## Inference boundary

engine.research_score requires offline=True, a trusted local bundle with independently pinned SHA-256, BEL-FEATURES-1, exact selected names in order, finite numbers and known category levels. Optional nulls must still include their keys. Missing required values or schema errors return UNAVAILABLE. A successful result is RESEARCH_ONLY with NO_TRADE. Joblib is executable serialization. Never load an untrusted path or caller-provided digest. Use historical eligible rows only, after enforcing the task cohort and cutoff. No API, scheduler or trading connection was added.
