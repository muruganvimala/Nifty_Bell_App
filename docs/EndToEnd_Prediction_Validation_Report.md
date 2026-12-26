# End-to-End NIFTY Prediction Validation Report

**Validation date:** 25 December 2026 (Asia/Kolkata)  
**Result:** Partial integration validation. Authenticated SmartAPI historical access and local Python model health succeeded. The complete prediction path was not validated because the .NET application has no SQL Server connection configured.

## Summary

| Area | Result | Evidence |
|---|---|---|
| .NET configuration | Blocked for prediction | No MarketData connection string was present in the process environment or appsettings; no prediction service is registered without it. |
| Python inference service | Passed | Local `/health` returned HTTP 200, V1, and the expected model hash. |
| Model and schema files | Passed integrity checks | SHA-256 values recorded below; feature schema has 75 names. |
| SmartAPI authentication | Passed | Existing configured Python client authenticated. No credentials or tokens are included in this report. |
| Current NIFTY instrument resolution | Passed | Fresh instrument master resolved the NIFTY 50 NSE index entry (`AMXIDX`); numeric token intentionally omitted. |
| SmartAPI historical read | Passed | Authenticated 5-minute historical response for 24 Dec 2026 passed the checks below. |
| SmartAPI WebSocket live updates | Not verified | A short after-hours probe was attempted, but no usable final collector status or incoming tick was captured. |
| SQL candle validation | Not run | SQL connection is not configured, so no database query was possible. Provider history is not SQL evidence. |
| .NET prediction endpoint with actual inference | Not run | A local POST correctly returned HTTP 503 because the market database is not configured. |
| Orders | None | No order endpoint or order operation was invoked. |

## 1. Configuration and integrity

The .NET process environment had no `ConnectionStrings__MarketData`, SQL connection variable, `MLInference__BaseUrl`, or SmartAPI credential variables. The appsettings files inspected also have blank database and SmartAPI fields. No User Secrets identifier is configured in the project. The prediction dependency is only registered when a nonempty MarketData connection string exists.

The Python project has an `.env` containing the expected Angel One credential key names. Values were not printed or copied into this report. Those credentials were used for the authenticated SmartAPI checks described below. Python SQL configuration was not present.

| Artifact | SHA-256 | Result |
|---|---|---|
| `models/nifty_lightgbm.joblib` | `93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170` | Available; V1 model health check passed |
| `data/raw/nifty_5min.csv` | `599578bc396c24254be92d0de2d294c125fe55616001860233ea08be94cada79` | Integrity recorded; file unchanged during validation |
| `models/nifty_feature_schema.json` | `d72300c84299789e795ccbebb5a846e4d612d4ae05b018513e8ebe5213ce8c46` | 75 features; integrity recorded |

The local Python FastAPI `/health` endpoint returned HTTP 200, `modelVersion` V1, and model hash `93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170`. The service was stopped after the check.

## 2. Database validation

No real SQL Server validation was possible. A local .NET API instance was started without database configuration and `POST /api/prediction/nifty` with `{"symbol":"NIFTY"}` returned:

```text
HTTP 503 Service Unavailable
Market database is not configured.
```

This confirms the application's current unconfigured-database diagnostic, not database connectivity or candle quality. No SQL records were queried, so completed-candle count, contiguity, OHLC validity, finalization, NULL-volume persistence, duplicates, and gaps in `MarketCandles` remain unverified.

## 3. Authenticated SmartAPI validation

Authentication succeeded using configured credentials. A fresh instrument master was retrieved and NIFTY 50 was resolved to the NSE index instrument (`AMXIDX`). An authenticated historical 5-minute candle request for 24 Dec 2026 returned 75 rows:

- Timestamps ranged from `2026-12-24 09:15 +05:30` through `2026-12-24 15:25 +05:30`.
- Timestamps were ordered, five-minute aligned, and had no duplicates.
- There were 74 adjacent five-minute steps.
- OHLC values passed the numeric/range validation used for the check.
- Volume was zero on all 75 provider rows; no row had NULL or positive volume.

These are provider-returned historical rows, not rows fetched from or persisted to SQL. No request latency was captured for this validation.

A WebSocket probe was attempted after market hours. The probe did not provide a usable final collector status or a captured incoming price update. Therefore WebSocket subscription, live tick arrival, collector health, and real-time candle persistence are **not verified**. The historical response cannot establish live feed behavior.

## 4. Prediction validation and measurements

The existing `.NET` prediction endpoint was not able to retrieve SQL candles or call the Python inference endpoint because SQL configuration is absent. As a result, this run did not validate completed SQL candle selection, 75-feature preparation from SQL records, application of the NIFTY V1 zero-volume compatibility path, an actual prediction response, or probabilities produced through the .NET endpoint.

| Measurement | Result |
|---|---|
| SQL retrieval duration | Not measured; no SQL connection |
| Feature preparation duration | Not measured through the API |
| Python inference duration for a live API request | Not measured; no .NET request reached Python inference |
| Total prediction API duration | Not reported as a successful prediction; request returned the configuration error above |
| Latest SQL input candle timestamp | Unavailable |
| Prediction timestamp / probabilities | Unavailable |

The model artifact and feature schema were available and the Python health endpoint reported the expected hash. This is model availability evidence only, not evidence of an actual prediction in this run.

## 5. Failure scenarios

| Scenario | Validation in this run |
|---|---|
| SQL unavailable / not configured | **Executed:** endpoint returned HTTP 503 with `Market database is not configured.` |
| Python unavailable | Not separately exercised against the .NET API; local Python `/health` was available during its check. |
| SmartAPI authentication failure | Not induced; authentication succeeded. Existing automated mocked tests cover provider failure paths; see test result below. |
| Insufficient candle history | Not exercised against a real SQL-backed endpoint. |
| Missing OHLC / invalid candle quality | Not exercised against SQL-backed prediction. |
| Missing volume | Provider historical response had zero values, not NULL. SQL NULL behavior was not observed in this run. |
| Model unavailable | Not induced; local model health succeeded. |
| Invalid probabilities | Not induced in a live endpoint call; automated tests cover response validation. |

## 6. Automated tests

The .NET solution test command `dotnet test NseMcpApi.slnx` completed successfully: **27 passed, 0 failed, 0 skipped**. The command restored/build-tested the .NET projects as part of the run.

The Python test suite completed in the project virtual environment with `.venv\Scripts\python.exe -m pytest -q`: **384 passed, 6 warnings, 163 subtests passed** in 54.49 seconds. Warnings include a scikit-learn serialized `LabelEncoder` version mismatch (artifact from 1.9.1, runtime 1.10.0) and scikit-learn deprecation warnings. An initial attempt with the global Python interpreter failed because it does not have pytest installed; the project virtual environment resolved that runner issue.

Automated tests use fixtures/mocks and are reported separately from the authenticated SmartAPI historical request. They do not establish SQL Server connectivity, WebSocket tick delivery, or successful full-path inference.

## 7. Remaining work to complete real end-to-end validation

1. Configure a usable SQL Server connection for the .NET application without exposing it in logs or reports.
2. Query real `MarketCandles` and validate the completed 5-minute sequence, OHLC, timestamps, NULL volume convention, duplicates, and gaps.
3. Run the authenticated WebSocket collector during market hours and capture subscription acknowledgement, incoming price updates, and collector health without placing orders.
4. Start the Python inference service and .NET API against the configured database, then call `POST /api/prediction/nifty` and capture timing, input candle timestamp, model hash, volume compatibility status, data quality, and actual probabilities.
Until these checks pass, the system is **not validated for live end-to-end prediction**. The original LightGBM model and dataset were not modified.
