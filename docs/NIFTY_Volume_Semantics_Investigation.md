# NIFTY volume semantics and LightGBM V1 compatibility

## Conclusion

For the existing NIFTY index V1 pipeline, numeric zero is the original
training-time representation for unavailable index volume. It is **not
evidence of zero actual exchange-traded index volume**. The original collector
passes the provider's sixth candle field through, and the cleaner explicitly
documents that index volume may be unavailable and retains zero without
fabricating a measurement.

The existing V1 model does not consume volume in any of its 75 features. Its
feature builder requires a numeric `volume` column and the original cleaner
rejects null, but the value is not used by any downstream feature formula.
Therefore, for V1 only, mapping a live null to the documented training zero
sentinel at the model adapter boundary is feature-equivalent to the observed
training input. This is a compatibility encoding, not measured volume.

Phase 5.2 implemented the explicit NIFTY V1 adapter convention described
below. Only the Python inference adapter converts a missing NIFTY V1 volume
to zero for model input. The source DTO and SQL `MarketCandle.Volume` remain
null. The response states that volume was unavailable and that the original
V1 zero convention was used. The feature order, original feature builders,
source data and model artifact remain unchanged. No authenticated live
prediction or SQL-table validation was performed.

## Evidence and root cause

### Original five-minute data

Read-only measurement of
`D:\Personal\Project_tut\NiftyLightGBM_App\data\raw\nifty_5min.csv`:

| Measure | Result |
| --- | ---: |
| Rows | 36,769 |
| Date span | 2024-12-09 09:15 IST to 2026-12-04 15:25 IST |
| Unique volume values | `{0}` |
| Zero volume | 36,769 / 36,769 (100%) |
| Missing volume | 0 / 36,769 (0%) |
| Minimum / maximum / variance | 0 / 0 / 0 |
| Missing OHLC / invalid OHLC | 0 / 0 |
| Duplicate timestamps / out-of-order | 0 / 0 |
| Five-minute timestamp alignment | All rows aligned |
| Raw CSV SHA-256 | `599578bc396c24254be92d0de2d294c125fe55616001860233ea08be94cada79` |

`reports/nifty_historical_quality.json` reports 104 successful historical
requests out of 104, 36,769 retained rows, zero volume on all rows, zero
missing values, 146 identical overlap duplicates removed, and 281 missing
five-minute intervals. It does not preserve original raw API responses, so
the per-row provider response cannot now be independently replayed.

`src/angel/historical_data.py` constructs each row directly from the
provider's six-field `[timestamp, open, high, low, close, volume]` payload and
converts that field to numeric. It contains no null-to-zero fill. The
historical quality report records 0 missing values and all-zero volume.
`src/preprocessing/data_cleaner.py` rejects missing volume with an explicit
“no volume was imputed” error; its zero-volume warning says “Index volume can
be unavailable” and retains zero unless strict volume validation is enabled.
Together these facts support zero as the index-data convention observed by
this pipeline. They do not prove whether the upstream provider's zero is a
formal sentinel or a provider limitation.

Angel One's published historical response shape includes a volume field and
its sample response shows zero. That is consistent with this convention but
not sufficient to establish that zero is a measured NIFTY index trade count.
[Official SmartAPI historical documentation](https://smartapi.angelbroking.com/docs/Historical).

### Training and inference code path

- `src/preprocessing/data_cleaner.py:60-118`: requires all OHLCV columns,
  converts them to numeric, rejects null/negative volume, accepts zero by
  default and logs that index volume can be unavailable.
- `src/angel/historical_data.py:104-114`: preserves the API row's volume
  field as numeric without filling nulls or zeros.
- `src/preprocessing/dataset_builder.py:101-109`: cleans raw candles, calls
  the V1 FeatureBuilder, and joins labels. `:139-142` records zero-volume
  diagnostics; it does not add volume to the feature matrix.
- `src/features/feature_builder.py:13-41`: requires the OHLCV column set,
  splits contiguous five-minute blocks, and concatenates candle, technical,
  and market-structure feature builders.
- `src/training/train.py:219-245`: selects the 75 dataset columns excluding
  only `timestamp` and `target`; the dataset has no `volume` column.
- `src/prediction/predict.py`: supplies the feature builder's 75 ordered
  outputs to the model. `src/inference_api.py` maps null to zero only in the
  NIFTY V1 model-input frame, behind
  `NIFTY_V1_ZERO_VOLUME_SENTINEL_ENABLED`; it leaves input objects and SQL
  values unchanged and marks response quality/compatibility fields.

The processed dataset `data/processed/nifty_ml_dataset.csv` has 12,055 rows,
75 feature columns, and `target`; it has no volume feature. The serialized
model and sidecar both have the same exact 75 names. Model SHA-256 is
`93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170`.
Neither model nor dataset was modified.

## Volume-dependent feature analysis

**There are no direct or indirect volume-dependent features in V1.** The
FeatureBuilder calls three builders:

| Builder | Output families | Inputs used by formulas | Volume effect |
| --- | --- | --- | --- |
| `build_candle_features` | OHLC, body/wicks/ranges, bullish/bearish flags, returns, patterns | OHLC | None |
| `build_technical_features` | EMA, RSI, ROC, MACD, ATR, Bollinger, ADX | Close and high/low | None |
| `build_market_structure_features` | Clock/session context, rolling price levels, structure and break flags | Timestamp, OHLC | None |

All 75 features have nonzero variance in the 12,055-row processed dataset;
there are zero constant feature columns. The 75-feature schema and all 75
feature-importance rows contain no `volume` or `vwap` feature. Therefore:

| Requested measurement | V1 result |
| --- | --- |
| Volume feature distribution | No volume feature exists. Raw input volume is constant zero. |
| Volume feature variance | Not applicable; raw volume variance is 0. |
| Volume-dependent feature importance | No such feature or importance row exists. |
| Effect of a non-negative numeric volume value on V1 features | None, provided the same OHLC/timestamps are used. |
| Effect of null volume | The Python V1 adapter supplies an internal zero sentinel; the database and input candle remain null. |

The zero sentinel is not passed to LightGBM as an input column. It only
satisfies the OHLCV validation contract used before feature creation.

## Historical and live semantics

| Source | Observed or implemented value | Semantic conclusion |
| --- | --- | --- |
| Original Python NIFTY CSV | Numeric zero for every row | Training convention; no actual index trade-volume evidence. |
| Python historical fetcher | Copies API sixth field; does not fill | Zero came through the collection pipeline, rather than an imputation step in that fetcher. The original raw responses are not archived. |
| SmartAPI historical docs | Six-field candle row; sample has volume zero | Supports an index-unavailable/zero convention, not a verified exchange index-volume measure. |
| Current SmartAPI live LTP feed | Parser emits `IncrementalVolume=null` | No volume field is delivered in this subscription path. |
| Current live candle rollup | Keeps volume null unless all five one-minute candles have volume | Current Python adapter returns `VolumeUnavailable`. |
| Richer quote/FULL fields | Docs describe `tradeVolume` | No authenticated NIFTY index quote was inspected; field meaning and index semantics remain unverified. |

The current SmartAPI WebSocket request uses mode 1 (LTP). Its parser reads
token, sequence, exchange timestamp, and price; it creates a tick with
`IncrementalVolume=null`. A richer documented quote mode has a `tradeVolume`
field, but that must not be assumed to be NIFTY index traded volume. No FULL
quote request was made because credentials were unavailable.
[Official SmartAPI WebSocket 2.0 documentation](https://smartapi.angelbroking.com/docs/WebSocket2).

## Safe inference options

### Option A: preserve null and reject

- **Compatibility:** Preserves source truth; does not match the numeric input
  requirement of the existing V1 preprocessing API.
- **Risk:** No live predictions from the current LTP collector. This is the
  current behavior and the safest choice until the V1 adapter contract is
  deliberately changed.
- **Required changes:** None. Continue returning an unavailable diagnostic.
- **Retraining:** None.

### Option B: explicit V1 zero sentinel at the feature adapter

- **Compatibility:** Supported by the evidence: all original training volume
  values are zero, no volume value affects any of the 75 feature calculations,
  zero passes the original cleaner, and the training feature matrix omits
  volume. For identical candles and timestamps, the 75 features are unchanged.
- **Risk:** The value must never be presented as measured volume. A broad
  null-to-zero rule could conceal missing volume for non-index instruments or
  future model versions. It must be gated to the NIFTY index V1 contract.
- **Required changes:** Implemented in Phase 5.2 at the Python inference
  boundary only. `NIFTY_V1_ZERO_VOLUME_SENTINEL_ENABLED` controls the
  NIFTY-only V1 branch (default `true`; set `false` to fail closed). SQL
  `Volume=NULL` is preserved. Response fields identify
  `volumeStatus=Unavailable`, `volumeCompatibility=OriginalV1ZeroConvention`,
  and `dataQuality=ValidWithUnavailableIndexVolume`. Regression tests compare
  the final 75 feature frame against the original zero-volume pipeline and
  verify real saved-model probability output on a historical fixture.
- **Retraining:** None for the existing V1 because the model feature matrix
  does not include volume. This must not be carried into a new feature schema
  without a separate review.

### Option C: another instrument's volume

- **Compatibility:** Not compatible with existing V1 semantics. NIFTY futures
  and ETFs represent different traded instruments, contract/roll or fund
  structure, and volume distributions.
- **Risk:** Silent substitution creates a different feature meaning and
  potential leakage/alignment errors. Existing V1 has no feature slot for it.
- **Required changes:** Treat it as a separately named experimental input;
  align only data available by the decision time, define contract rollover
  and instrument mapping, add a new schema/version, evaluate chronological
  holdouts, and keep the current V1 baseline unchanged.
- **Retraining:** Required for any model that consumes the substitute volume
  as a feature. Do not pass it into current V1 as `volume`.

## Recommendation and limits

Option B is implemented for NIFTY V1 as a model-input compatibility sentinel,
not a volume measurement. It is configurable through
`NIFTY_V1_ZERO_VOLUME_SENTINEL_ENABLED` and applies only to the fixed V1
endpoint and NIFTY symbols. SQL null remains unchanged. It is not a generic
volume imputer and is not applied to other symbols or model versions.

No SQL connection, SmartAPI credentials, or configured user-secrets store was
available in the inspected environment. Consequently, SQL candle values,
current SmartAPI historical responses, richer live index quote fields, and
authenticated live model probabilities remain unverified. Historical CSV
evidence establishes feature compatibility, not live market-data quality or
live readiness.

## Test results

The final Python suite result is **384 passed, 6 warnings, 163 subtests
passed**. The .NET solution result is **27 passed**. No broker or SQL
integration test was run. Before/after hashes remained unchanged:

- Model SHA-256: `93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170`
- Raw NIFTY CSV SHA-256: `599578bc396c24254be92d0de2d294c125fe55616001860233ea08be94cada79`
- Feature schema SHA-256: `d72300c84299789e795ccbebb5a846e4d612d4ae05b018513e8ebe5213ce8c46`
