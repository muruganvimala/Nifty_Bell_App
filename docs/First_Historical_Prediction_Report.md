# First historical NIFTY V1 prediction

The historical API request succeeded with HTTP 200 and status `available`. The model selected **UP**. This run verifies integration for one historical cutoff. It does not establish predictive accuracy or live readiness.

## SQL correction

The verified target was `DESKTOP-8IQS2SO\SQLEXPRESS123`, database `NiftyMarketData`. The first preview failed at parse time because SQL Server 10.50 does not support THROW. The [correction script](NiftyMarketData_HistoricalQuality.sql) now uses RAISERROR with rollback and checks the full exception rows and all original IDs before commit. The revised preview matched the expected counts. The approved run set @Apply to 1 in memory only. The saved default remains 0.

| Quality | Before | After |
|---|---:|---:|
| Unknown (0) | 2,254 | 4 |
| HistoricalValidated (4) | 0 | 2,250 |
| Total | 2,254 | 2,254 |

The transaction committed with zero open transactions and XACT_STATE() = 0. A separate connection verified 1,875 one-minute and 375 five-minute quality-4 rows. No rows were deleted. IDs 76, 152, 228 and 304 at 15:35 IST on December 18, 21, 22 and 23 stayed unchanged. Only DataQuality was updated. No migrations ran.

## Historical request and input

```http
POST /api/prediction/nifty
Content-Type: application/json

{"symbol":"NIFTY","asOfUtc":"2026-12-24T08:30:00Z"}
```

SQL and the FastAPI runtime both confirmed 57 distinct, finalized five-minute candles on December 24, 2026, all quality 4. Starts ran from 09:15 to 13:55 IST (03:45 to 08:25 UTC). The last bar ended at 14:00 IST. No later candles entered the request. The returned timestampUtc was 2026-12-24T08:25:00+00:00, the last input start.

The .NET API sent candles. Python built eight rows after warmup with 75 columns in the exact schema order. V1 used the last row at 13:55 IST. Temporary in-process timing and input observations wrapped the original functions without changing their outputs or source files.

All 57 SQL volume values were already numeric zero. The adapter reported Unavailable, OriginalV1ZeroConvention and ValidWithUnavailableIndexVolume. No null substitution was needed in this request. The adapter tests cover in-memory null handling. No volume was written.

## Actual LightGBM result

| Class | Probability |
|---|---:|
| DOWN (0) | 0.3425646396309137 |
| SIDEWAYS (1) | 0.27886447143973686 |
| UP (2) | 0.37857088892934937 |

The single local POST took 405.82 ms including SQL and HTTP. FastAPI /predict took 141.70 ms, including 89.91 ms for feature generation. These nested timings exclude service startup. Model-only latency was not isolated.

## Integrity and tests

SHA-256 values matched before execution and after tests. The V1 response hash also matched the model file.

| File | SHA-256 |
|---|---|
| nifty_lightgbm.joblib | `93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170` |
| nifty_feature_schema.json | `D72300C84299789E795CCBEBB5A846E4D612D4AE05B018513E8EBE5213CE8C46` |
| nifty_5min.csv | `599578BC396C24254BE92D0DE2D294C125FE55616001860233EA08BE94CADA79` |

- dotnet build NseMcpApi.slnx succeeded with zero warnings and errors.
- dotnet test NseMcpApi.slnx --no-build passed 66 tests with zero skips.
- pytest integration_tests/test_inference_api.py tests/test_prediction_availability_gate.py passed 29 tests including the real model fixture. Three warnings concerned the LabelEncoder version.

## Remaining limitations

The saved LabelEncoder used scikit-learn 1.9.1 and the runtime used 1.10.0. Verify reproducibility in a matching environment before deployment. The live hosted collector was disabled and reported Stopped. Both local services were stopped after the request. No orders, live collection, retraining or new backfill occurred.
