# ML prediction API

## .NET API

`POST /api/prediction/nifty` takes `{"symbol":"NIFTY"}`. The accepted symbols
are `NIFTY` and `NIFTY 50`. It queries completed five-minute candles from the
existing SQL repository and forwards them to the configured Python inference
service.

`GET /api/prediction/nifty/latest` performs the same request for NIFTY.

Expected available response fields are `symbol`, `status`, `prediction`,
`probabilities`, `modelVersion` (`V1`), `modelHash`, `timestampUtc`,
`volumeStatus`, `volumeCompatibility`, and `dataQuality`. Prediction and
probabilities come from the loaded original model. An unavailable result has
`prediction: null` and a reason. SQL/model-service unavailability is surfaced
as HTTP 503/502 respectively.

## Python service

Start with `uvicorn src.inference_api:app`. `GET /health` returns service
status and current model hash. `POST /predict` is an internal endpoint taking
an ordered array of completed five-minute candles:

```json
{
  "symbol": "NIFTY",
  "candles": [{
    "timestampUtc": "2026-12-25T08:55:00Z",
    "open": 26000.0,
    "high": 26010.0,
    "low": 25995.0,
    "close": 26005.0,
    "volume": null,
    "isFinal": true,
    "dataQuality": 2
  }]
}
```

`modelVersion` defaults to V1; other versions and symbols are rejected.
`dataQuality` values match the .NET enum: 2 is Observed and 3 is Complete.
The request above shows the original SQL value, which remains null in the
database and in .NET transport.
The setting `NIFTY_V1_ZERO_VOLUME_SENTINEL_ENABLED` defaults to `true`; set it
to `false` to reject null volume. For NIFTY V1 only, a null input is
represented internally as `0.0` because every original training volume value
is zero and no V1 feature uses volume. The SQL row and request candle remain
null. The response identifies `volumeStatus=Unavailable`,
`volumeCompatibility=OriginalV1ZeroConvention`, and
`dataQuality=ValidWithUnavailableIndexVolume`. This sentinel is not actual
NIFTY traded volume. Existing numeric zero values are reported as unavailable
under the same convention; only null values require an internal zero input.
Prediction still requires the original history,
timestamp, finality, and decision-window gates.

Example available response shape; probability values are calculated at
runtime:

```json
{
  "symbol": "NIFTY",
  "status": "available",
  "prediction": "<DOWN|SIDEWAYS|UP>",
  "probabilities": {"DOWN": "<runtime>", "SIDEWAYS": "<runtime>", "UP": "<runtime>"},
  "modelVersion": "V1",
  "modelHash": "<sha256>",
  "timestampUtc": "<latest candle UTC start>",
  "volumeStatus": "Unavailable",
  "volumeCompatibility": "OriginalV1ZeroConvention",
  "dataQuality": "ValidWithUnavailableIndexVolume"
}
```
