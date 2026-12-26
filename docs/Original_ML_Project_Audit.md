# Original NIFTY LightGBM project audit

Inspected project: `D:\Personal\Project_tut\NiftyLightGBM_App`.
The original Python test suite was run before changes: **369 passed, 163
subtests passed, 3 warnings** (`pytest -q`, 2026-12-25). Existing training,
feature, collection, model, and dataset files were left untouched; separate
integration modules and tests were added as listed in the integration report.

## Structure and dependencies

The project is a Python application with `src/` modules for features,
preprocessing, labeling, training, prediction, and Angel One collection;
`config/` settings; `tests/`; `data/`; `models/`; `reports/`; and an
`app/backend` .NET application. The checked-in `requirements-lock.txt`
includes LightGBM 4.7.0, pandas 3.1.2, NumPy 2.5.5, scikit-learn 1.10.0,
joblib 1.6.0, and SmartAPI 1.5.5. The loaded model emitted an
`InconsistentVersionWarning`: its `LabelEncoder` was serialized with
scikit-learn 1.9.1 while the current environment has 1.10.0.

## Data, labels, features, and training

- Raw file: `data/raw/nifty_5min.csv`, columns `timestamp, open, high, low,
  close, volume`.
- Processed file: `data/processed/nifty_ml_dataset.csv`, 13,137,868 bytes;
  75 feature columns plus `target` (and timestamp index in CSV).
- Model: `models/nifty_lightgbm.joblib` (495,709 bytes), with two existing
  same-size backup artifacts. Model and datasets were not written.
- The V1 schema is `models/nifty_feature_schema.json`: 75 ordered features,
  exactly the list in the compatibility report.
- `src/features/feature_builder.py` builds candle geometry, technical
  indicators, and market structure features independently for contiguous
  five-minute blocks. It requires OHLCV columns and drops incomplete rows.
- `src/labeling/target_generator.py` labels candle *t* by the next contiguous
  five-minute candle's close return: UP above the configured threshold, DOWN
  below its negative, otherwise SIDEWAYS. The default threshold is 0.0002
  (2 bps); the final row and gaps have no target. Numeric mapping is
  DOWN=0, SIDEWAYS=1, UP=2.
- `src/training/train.py` uses chronological 70/15/15 partitions, excluding
  adjacent boundary samples. It fits a multiclass LightGBM model. The stored
  bundle has `format_version=1`, 1,000 estimators, learning rate 0.03,
  feature fraction 0.8, bagging fraction 0.8/frequency 5, balanced class
  weights, 31 leaves, and L2 2.0. Existing reports and evaluation artifacts
  remain in `reports/` and `models/`; this integration did not recalculate
  model metrics or retrain.
- `reports/nifty_training_report.json` records 12,055 total samples, with
  train/validation/test sizes 8,437/1,806/1,808 and 4 purged boundary rows.
  It records test accuracy 0.3899, balanced accuracy 0.3872, macro F1 0.3859,
  and log loss 1.0786. Recorded test precision/recall/F1: DOWN
  0.3191/0.2875/0.3025, SIDEWAYS 0.4656/0.4760/0.4708, UP
  0.3717/0.3980/0.3844. These existing metrics were not recomputed.

## Prediction and data collection

`src/prediction/predict.py` runs the same FeatureBuilder and the bundle's
ordered feature names, then returns class probabilities. V1 availability
requires 50 contiguous five-minute candles, the latest candle to be complete
and fresh (default 15 minute age), and decision time 13:20–15:20 Asia/Kolkata.
It does not define 1-minute features. Existing Angel One collection code is
under `src/angel/`; it is separate from this SQL integration. There is no
Python SQL Server candle reader in the original pipeline. The Python project
also includes an `app/backend` .NET prediction application whose existing
`PredictionService` uses a `MockPredictionSource` and history interface; it is
not the LightGBM inference bridge.

The model pipeline requires a `volume` column although none of its 75 V1
features uses volume. Null volume is therefore not synthesized or replaced;
the inference adapter rejects it because the original cleaner/pipeline
requires numeric OHLCV.

## Bundle verification and test scope

The existing trusted local artifact was loaded read-only for compatibility
inspection. Its bundle keys are `model`, `feature_names`, `classes`, and
`format_version`; the bundle and sidecar feature names match in order (75),
the estimator has 75 inputs, and both bundle and estimator classes are
`[0, 1, 2]`. SHA-256:
`93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170`.
This is identity information, not model-quality or provenance validation.

The Python repository had pre-existing uncommitted changes in
`PHASE2_REPORT.md`, `app/frontend/package-lock.json`,
`app/frontend/package.json`, `src/angel/live_collector.py`, and
`tests/test_live_collector_volume.py`. They were left untouched.
