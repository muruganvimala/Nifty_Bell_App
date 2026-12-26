# ML integration report

## Result

The original LightGBM model remains the baseline. The .NET API reads final
five-minute NIFTY candles from the existing `MarketCandles` repository and
posts them to a Python FastAPI adapter. The adapter validates candle quality
and OHLC, applies the explicit NIFTY V1 unavailable-volume sentinel only in
its in-memory model-input frame, calls the original
`src/prediction/predict.py` and `FeatureBuilder`, and responds with actual
model probabilities, `modelVersion: V1`, and the artifact SHA-256 as
`modelHash`. The .NET candle DTO and SQL `MarketCandle.Volume` remain null.
The existing 75 features are unchanged. This sentinel is not actual traded
volume and does not establish live readiness.

## Data flow

1. `POST /api/prediction/nifty` or `GET /api/prediction/nifty/latest` asks
   `PythonMarketPredictionService` for the latest prediction.
2. The .NET service reads up to two days of stored five-minute candles from
   `IMarketCandleRepository`, keeps final candles, and sends symbol, UTC candle
   start, OHLC, nullable volume, finality, and quality to Python.
3. `/predict` rejects duplicates, invalid OHLC, misaligned timestamps,
   non-final/unverified rows, and invalid numeric volume. For null volume it
   supplies `0.0` only when symbol is NIFTY/NIFTY 50, model version is V1,
   and `NIFTY_V1_ZERO_VOLUME_SENTINEL_ENABLED=true`. It invokes the existing
   predictor, which applies the original contiguous-history, freshness,
   completion, and decision-window checks. The adapter does not write to SQL
   and never labels the sentinel as measured volume.
4. The response carries symbol, status, actual class/probabilities when
   available, model version, model hash, candle UTC timestamp, volume status,
   compatibility marker, and data quality.

The Python SQL reader is a separate parameterized access path for SQL-backed
research and incremental data loading. It supports one- and five-minute
queries by date range or latest completed rows. The online .NET-to-Python
request uses the existing .NET repository so there is one SQL connection
owner in the online path.

## Configuration and operation

Install the original Python dependencies and the adapter extras:

```powershell
cd D:\Personal\Project_tut\NiftyLightGBM_App
.\.venv\Scripts\python.exe -m pip install -r requirements-lock.txt
.\.venv\Scripts\python.exe -m pip install -r src\integration_requirements.txt
```

Set `SQL_CONNECTION_STRING` only for Python SQL reader usage. It must have
read permission on `dbo.MarketCandles`; use environment or secret storage,
not source-controlled files. For the online path, set .NET
`ConnectionStrings__MarketData` and `MLInference__BaseUrl` (default
`http://127.0.0.1:8000`). Run the inference process from the Python project
root so the original imports and model path resolve:

```powershell
.\.venv\Scripts\python.exe -m uvicorn src.inference_api:app --host 127.0.0.1 --port 8000
```

`NIFTY_V1_ZERO_VOLUME_SENTINEL_ENABLED` controls only null-volume handling
inside the Python NIFTY V1 adapter. It defaults to `true` based on the
verified training convention; set it to `false` to reject null volume. Its
meaning is “index volume unavailable, represented internally using the
original V1 zero convention,” not actual traded volume.

Do not expose the inference port publicly without an authenticated private
service boundary. Existing market schema migrations must be reviewed/applied
using the project's existing migration process before DB access; this work
does not apply migrations or create tables.

## Endpoints

```http
POST /api/prediction/nifty
Content-Type: application/json

{"symbol":"NIFTY"}
```

```http
GET /api/prediction/nifty/latest
```

Python internal endpoint:

```http
POST /predict
Content-Type: application/json
```

The .NET API accepts `NIFTY` or `NIFTY 50`; Python accepts the same values.
Both public .NET routes calculate a fresh result from the latest stored
candles. Prediction history persistence and `/history` are not implemented;
the existing database had no prediction table, and no duplicate table was
introduced. The result is returned directly rather than stored.

## Verification

- Baseline original Python suite before any change: 369 passed, 3 warnings,
  163 subtests passed.
- Python suite after all additions: 376 passed, 4 warnings,
  163 subtests passed (3 scikit-learn deprecation warnings and the
  existing model LabelEncoder version warning).
- `dotnet restore NseMcpApi.slnx`: passed.
- `dotnet build NseMcpApi.slnx --no-restore`: passed, 0 warnings/errors.
- `dotnet test NseMcpApi.slnx --no-build`: passed, 25 tests, including a
  mocked Python HTTP response test.
- Phase 5.2: Python suite **384 passed, 6 warnings, 163 subtests passed**;
  `dotnet build` succeeded with 0 warnings/errors and `dotnet test` passed
  **27 tests**. An offline historical CSV fixture ran through the original
  saved model and returned its real probabilities; this is not a live result.
- No automated test connected to SQL Server or a broker. SQL access and HTTP
  prediction tests use mocked data/inference.

## Limitations

- The current bundle emits a scikit-learn warning because its LabelEncoder
  was serialized with 1.9.1 and the active environment has 1.10.0. It loaded
  and compatibility checks passed, but a controlled dependency-pinned runtime
  verification is still advisable.
- The live index feed still has no verified traded volume. V1 now accepts
  null only through the internal zero sentinel, and the response explicitly
  marks volume unavailable. This does not verify real SQL/provider data.
- Existing historical rows may have `DataQuality=Unknown`; the adapter only
  accepts Observed/Complete quality. Those rows therefore need valid
  provenance/quality classification before they can be used.
- The stored model only supports five-minute inputs and its 13:20–15:20 IST
  decision window. One-minute data is available to the SQL reader for future
  research but is not a V1 input.
- API-to-API behavior was tested with mocked inference. No configured live
  SQL Server or running Python process was available for a deployment smoke
  test.
- The .NET service reads a maximum two-day window; the original prediction
  availability gate is responsible for refusing gaps or insufficient warmup.
