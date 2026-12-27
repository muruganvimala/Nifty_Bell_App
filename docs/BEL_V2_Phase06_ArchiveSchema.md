# Phase 6 · Physical archive and Python interoperability

Both BelV2.Derivatives.EnableArchive and the Phase 5A writer must be enabled in addition to collection. All remain off. The production host requires live mode for an enabled archive. Tests create new synthetic-only temporary roots. No historical files are rewritten.

The existing bounded queue writes Zstandard Parquet files, atomic manifests, receipts and per-file SHA-256. Physical partitioning is capture mode / BEL / year / month / day / dataset / session. Archive and row schema versions are 1. The five new datasets use BEL-DERIVATIVES-1. Existing microstructure rows retain BEL-MICRO-1.

| Dataset | Row contents |
|---|---|
| futures_quotes | One accepted futures packet with identity, top of book, trade, cumulative volume and absolute OI |
| option_quotes | One accepted option observation including strike, side and optional separately clocked provider fields |
| futures_features | Decision clock, spot, futures including references, positioning and divergence with optional context |
| options_features | One feature snapshot per monitored expiry at a decision, including leg identities and coverage |
| derivatives_diagnostics | Observation counters, losses, queue and most recent rejection |

TimestampUtc and ExchangeTimestampUtc record exchange time for quotes. ReceivedTimestampUtc is local receipt. AvailableAtUtc is processing availability. Derived rows use calculation completion as their physical row timestamp, with decision time and per-input clocks inside Payload. UTC times in Parquet are signed 100 ns ticks since Unix epoch. Strike and Price are invariant decimal strings. OI, Volume and sequence are nullable integers. Payload is JSON with nested identities, exact numeric values, quote clocks and feature fields. Use decimal parsing in research. The capture mode and IsSynthetic flag must agree. DataQuality and MissingDataReason describe the row. Always inspect individual leg quality and coverage too.

Use src/bel_v2/archive_reader.py load with DERIVATIVE_GROUPS, explicit mode and session. derivative_asof applies both clocks and retains the latest per instrument and expiry. Restrict to the required continuity segment and inspect ages before using it. Cross-instrument sequence numbers are independent. The existing depth point_in_time function keeps separate same-snapshot joins. .NET replay verifies physical derivative files in validation mode. Depth replay does not reconstruct option chains or simulate Greeks.

## Physical evidence

The test DerivativeBenchmarkArchiveAndNotifications creates new isolated files in a random temporary directory. Set BEL_DERIVATIVE_FIXTURE to that root for tests/test_bel_v2_derivatives.py. The standalone run yielded 80 futures and 880 option quote rows. Python PyArrow checked all 960 prices, OI values, tokens and exchange timestamps against payloads, the final ₹0.25 basis, 1.5 partial PCR and 1,000 accepted events. .NET re-read every file through checksum verification. The synthetic example uses fixed quantities to check transport, with no inference about traded market conditions.

| Standalone Zstd dataset | File bytes |
|---|---:|
| futures_quotes | 13,713 |
| option_quotes | 29,905 |
| futures_features | 99,146 |
| options_features | 191,773 |
| derivatives_diagnostics | 25,558 |
| Total | 360,095 |

## Planning envelopes

Illustrative 375-minute day, one update/s per contract plus one spot update/s, no coalescing, 22,500 seconds. Reserve 200 compressed bytes per raw quote and 1,000 bytes per observation for combined features and diagnostics at eleven strikes. Double the latter to 2,000 bytes at 21 strikes. Use decimal MB. These allowances exceed the repetitive fixture average and are not capacity guarantees.

| Contracts | Raw MB | Total MB including feature writes on spot |
|---|---:|---:|
| One future | 4.5 | 49.5 |
| Two futures | 9 | 76.5 |
| Eleven strikes, 22 legs | 99 | 616.5 |
| Two futures plus eleven strikes | 108 | 670.5 |
| Two futures plus 21 strikes | 198 | 2,223 |

Scale by measured packet rates. Add room for manifests, temporary files, simultaneous depth capture and recovery. Measure changing real prices and IV, queue saturation, compression and disk headroom before provisioning. The shared archive can drop data under load. Fail research coverage on drops or continuity breaks.
