# Prediction persistence and monitoring design

This is a proposal only. No prediction entity, table, migration, or automatic
migration application was added in Phase 5.

## Proposed entity

`PredictionHistory` belongs in the existing prediction domain/application
model, with an EF mapping in the existing Infrastructure DbContext. It stores
prediction outputs only; it does not duplicate `MarketCandles`.

| Field | Suggested type | Rule |
| --- | --- | --- |
| `Id` | `long` identity | Primary key. |
| `Symbol` | `nvarchar(32)` | Canonical `NIFTY`. |
| `PredictionClass` | `nvarchar(16)` or small enum | DOWN, SIDEWAYS, or UP. |
| `DownProbability` | `decimal(9,8)` | 0 through 1. |
| `SidewaysProbability` | `decimal(9,8)` | 0 through 1. |
| `UpProbability` | `decimal(9,8)` | 0 through 1; sum must be within a defined tolerance of 1. |
| `ModelVersion` | `nvarchar(64)` | Version label for the V1 model contract. |
| `ModelHash` | `char(64)` | SHA-256 of loaded model artifact. |
| `PredictionTimeUtc` | `datetimeoffset` | UTC time inference completed. |
| `InputCandleTimeUtc` | `datetimeoffset` | UTC start time of latest input five-minute candle. |
| `DataQuality` | enum/string | Preserve observed/complete and volume availability status. |
| `InferenceDurationMs` | `int` | Non-negative end-to-end duration. |

The current Python contract uses the artifact hash as `modelVersion`. Before
persisting, either preserve that exact value and omit a redundant `ModelHash`,
or revise the version contract to a stable V1 label and retain the hash in
`ModelHash`. Do not store two fields with different undocumented meanings.

## Constraints and migration

Add a unique index over `(Symbol, ModelVersion, InputCandleTimeUtc)` to prevent
duplicate predictions for one model and input candle. If model version is
hash-based this naturally allows one result per artifact/input pair. Save the
prediction in a transaction and treat duplicate-key conflicts as an
idempotent no-op. Add check constraints for probability range and non-negative
latency if supported by the SQL Server version in use.

The migration should create only `PredictionHistory` and its indexes. Review
the generated migration and SQL Server compatibility before applying it with
the repository's normal EF migration process. Do not run `Database.Migrate`
at application startup.

## Monitoring proposal

Expose a read-only prediction diagnostics endpoint and structured metrics for:

- latest successful prediction UTC timestamp;
- latest input candle UTC start, age, finality, and quality;
- model status, model version/hash, and Python `/health` state;
- missing/null volume count and missing required feature names;
- contiguous five-minute count and V1 window gate result;
- inference and end-to-end latency histograms;
- invalid probability response count, timeout count, and upstream error count.

Do not put credentials, tokens, or candle payloads into logs. Health should
distinguish `service unavailable`, `input unavailable`, `model unavailable`,
and `prediction available`. The Phase 5 API client now rejects malformed
probability responses and maps upstream timeout to HTTP 504; persistent
metrics and the diagnostics endpoint remain a follow-up item.
