# BEL V2 Phase 3 · Storage and replay

## Implemented boundary

IMarketDepthSnapshotStore uses an in-memory dictionary keyed by symbol. BEL alone is subscribed by this feature. Read through IBelMarketDepthService for session, generation and freshness checks. The bounded channel holds owned packet arrays. The rolling history retains a compact set of numeric observations, shared across horizons. No SQL depth table, EF mapping or migration. SQL Server Express 2008 R2 stays at compatibility 100.

IMarketDepthArchive defines the asynchronous append contract. No persistent writer is registered. EnableRawArchive defaults to false and true fails startup validation until a storage adapter and retention controls are approved. There is no automatic replay after a crash. Treat missing history as unavailable.

## Capacity estimates, not benchmark results

A regular session has 22,500 seconds. At 379 bytes per Snap Quote frame, one symbol uses the following payload alone. Account separately for mode 2, transport, timestamps, telemetry and operational overhead.

| Updates/s | Raw bytes/s | Frames/session | Decimal MB/session | Decimal GB / 250 sessions |
|---:|---:|---:|---:|---:|
| 1 | 379 | 22,500 | 8.53 | 2.13 |
| 5 | 1,895 | 112,500 | 42.64 | 10.66 |
| 10 | 3,790 | 225,000 | 85.28 | 21.32 |
| 100 | 37,900 | 2,250,000 | 852.75 | 213.19 |

At the default 10,000 queue slots, full 379-byte payloads alone occupy 3.79 MB plus frame metadata, array headers and queue overhead. The socket reuses an 8 KiB scratch buffer per connection. The history cap of 30,000 observations is about five minutes at 100 updates/s. A point has a timestamp, four decimals and two nullable decimals, roughly 128 bytes before runtime padding. Budget several more MiB for queue backing arrays, snapshot objects and transient allocations. Measure actual managed heap, pauses, queue age and drop counts. The cap supersedes duration under bursts. Reduced coverage and windowEvictions reveal the loss.

## Future Parquet design only

1. Confirm storage and replay rights. Partition as symbol=BEL/trading_date=YYYY-MM-DD using NSE date. Use schema-versioned immutable segments and record the session ID, instrument master version, source, exchange and receive timestamps, observed sequence, level ordinal, nullable book values, quote totals, validity and loss markers. Preserve ordering for ties by a local ingestion ordinal. Exclude authentication data.
2. Keep binary capture distinct from parsed snapshots. If licensed, retain original bytes with a matching decoder version for forensic reparse. The current archive contract covers parsed snapshots only. Use columnar integers for paise and quantities, explicit precision for derived features and nullable columns for missing ranks. Benchmark Zstandard against Snappy on representative feeds. Do not assume a compression factor.
3. Use a separate bounded writer queue and batch by time and size. Benchmark sustained writes above observed peak with headroom. Flush to a temporary part, validate footer, row count, time range and digest, atomically publish then update a manifest. Quarantine incomplete parts and reconcile manifests on restart. Expose write failures and lost ranges.
4. Require operator-approved retention days, maximum bytes, minimum free space, access controls, encryption and independent recovery copies before enabling. Pause archiving and alert at the limit. No automatic deletion is implemented.
5. Replay by original receipt order through the same validity rules with a controlled clock. Make disconnects and loss markers explicit. Never read later data into an earlier decision. Compare derived metrics against fixed reference packets and verify cross-session resets. Store only approved summaries and references in SQL if a future need is proven.
