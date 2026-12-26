# Feature and candle mapping

## Baseline input

The existing model is a five-minute NIFTY model. The runtime uses the original
`FeatureBuilder` without adding or reordering features. It requires
`open, high, low, close, volume` and a chronologically sorted timestamp index.
Its output is ordered by the model bundle's `feature_names` and checked
against the 75-name sidecar.

| .NET MarketCandle | Python input | Mapping |
| --- | --- | --- |
| `Symbol` | request symbol | Only NIFTY/NIFTY 50 is accepted by this inference API. |
| `Interval` | five-minute baseline | 1-minute data can be read from SQL but is not fed to V1. |
| `StartUtc` | timestamp index | UTC instant converted to Asia/Kolkata, preserving candle start semantics. |
| `Open`, `High`, `Low`, `Close` | same lowercase columns | Decimal values passed as numeric values. |
| `Volume` nullable | `volume` | Null causes explicit unavailable response; no volume is fabricated. |
| `IsFinal` | completed-candle gate | Only final candles are sent to inference. |
| `DataQuality` | quality check | Unknown/Sparse rows are rejected; observed/complete rows pass if OHLCV validates. |

SQL storage is UTC `datetimeoffset`; Python SQL reads use UTC bounds and
parameterized queries. Request dates are inclusive local calendar dates in
the SQL adapter and converted to a half-open UTC range. Duplicate timestamps
are rejected at the inference boundary. Missing five-minute intervals split
the original feature builder into contiguous blocks; the existing availability
gate can return unavailable instead of bridging the gap.

## 1-minute data and future experiment

The original model has no 1-minute feature path. SQL access can query that
interval for research, but it is deliberately not merged into the 75-feature
baseline. Any future multi-timeframe experiment must join only candles whose
end time is at or before the five-minute prediction timestamp, retain the
original test chronology, and receive a separate schema/model identity.

## Important runtime consequence

The original predictor applies its 13:20–15:20 IST decision window and
requires a completed candle, a contiguous warmup, and numeric volume. The
.NET adapter preserves these gates; it does not turn an unavailable row into a
prediction.
