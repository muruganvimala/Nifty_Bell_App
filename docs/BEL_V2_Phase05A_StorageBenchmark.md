# BEL V2 Phase 5A · Physical archive benchmark

2026-12-27 IST. Local Windows Release test host. Instruments, clocks and prices were synthetic. Actual binary frames, queues, calculators, filesystem writes, codec work, footer checks, SHA-256, publication, manifest updates, .NET reads, Python reads and offline replay were used. No broker or SQL data fed the benchmark.

## Paired runs

Isolated ArchiveLoad suite. Wall times include startup effects and final backlog drain. The first three input rates were paced for three seconds. CPU is cumulative process CPU seconds during the case, RSS is end working set in MiB. Write latency is per part including validation, checksum, receipt and rename. It excludes the later manifest save. P95 and P99 use nearest rank. The small runs produced only five parts, so their upper percentiles coincide.

| Input/s | Snapshots | Archive | Wall s | CPU s | RSS | Queue peak | Parts | Parquet bytes | Mean/P95/P99 ms |
|---:|---:|---|---:|---:|---:|---:|---:|---:|---|
| 100 | 300 | off | 3.001 | 0.17 | 207.1 | — | 0 | 0 | — |
| 100 | 300 | Zstd | 3.750 | 1.28 | 209.8 | 0.01% | 5 | 95,851 | 73.10 / 106.62 / 106.62 |
| 500 | 1,500 | off | 3.024 | 0.33 | 208.5 | — | 0 | 0 | — |
| 500 | 1,500 | Zstd | 4.466 | 1.73 | 213.3 | 0.03% | 5 | 264,647 | 206.03 / 417.88 / 417.88 |
| 1,000 | 3,000 | off | 3.063 | 2.14 | 80.1 | — | 0 | 0 | — |
| 1,000 | 3,000 | Zstd | 7.534 | 7.78 | 127.9 | 0.04% | 5 | 482,155 | 766.32 / 1,300.35 / 1,300.35 |
| 1,000 virtual | 301,000 | off | 21.783 | 19.03 | 206.0 | — | 0 | 0 | — |
| 1,000 virtual | 301,000 | Zstd | 175.521 | 195.75 | 322.1 | 60% | 262 | 41,772,575 | 597.21 / 1,230.71 / 1,438.20 |

For each short enabled run with N observations the dataset counts were N depth, N book, N−1 flow, N−1 liquidity, zero event and two diagnostic rows. Disabled runs wrote zero. Across the long enabled run there were 301,000 depth, 301,000 book, 300,999 flow, 300,999 liquidity, 6,900 lifecycle changes and 2 diagnostic rows. Total 1,210,900 dataset rows from 301,002 envelopes. Zero dropped, duplicate, failed or pending envelopes after drain. The test process peak working set reached 714 MiB. Peaks are process-wide, not incremental allocation.

The 301-second scenario used millisecond timestamps advanced in 500-frame batches. The harness waited for prior depth work and limited accelerated input when archive backlog exceeded 35,000. The production producer uses TryWrite and never waits for archive capacity. Batch size was 5,000, timer 300 s and drain allowance 180 s. Short tests thus exercise final drain. The sustained end-to-end rate including drain was about 1,715 snapshots/s enabled versus 13,818/s disabled. This is not a 301-second wall-clock soak or a production throughput guarantee. Validate the shorter default shutdown deadline and real burst loads before capture.

## Codec comparison

On identical 5,000 depth rows, three files per codec, including the first cold iteration:

| Codec | Bytes/part | Wall ms by run | Process CPU ms by run |
|---|---:|---|---|
| Snappy | 398,091 | 670.16, 165.77, 111.36 | 640.62, 171.88, 125.00 |
| Zstd | 166,343 | 995.33, 795.06, 832.94 | 1,250.00, 1,250.00, 1,390.62 |

The matched ten-second pipeline workload also wrote 16 parts per codec with 10,000 depth and book rows each, 9,999 flow and liquidity each, 864 event changes and 2 diagnostics. Snappy used 3,933,731 bytes and 2.670 wall seconds (2.98 CPU s). Zstd used 1,598,753 bytes and 7.146 wall seconds (7.42 CPU s). File GUIDs differ across runs. Zstd is the disabled configuration's space-oriented default. Prefer testing Snappy if CPU, queue or shutdown limits dominate. Both codecs passed Python interoperability.

## Retention and verification

Phase 5 previously retained 30,000 raw observations, evicted 271,000 and had 10% long OFI coverage. New depth and per-flow-window limits default to 310,000. They grow on demand. The inclusive 300 s OFI endpoint at 1 kHz needs 300,001 observations. Phase 3 also retains stale-hold lookback. No price or imbalance approximation replaces the existing exact queues. Each of 5, 15, 30, 60, 180 and 300 s reached 100% retained time coverage. Phase 5 still uses one-second occupied buckets for its median baseline. These do not prove individual event completeness. Rates above capacity can again reduce coverage. Explicit lower settings still work. Depth reads scan retained points, so profile lock contention with clients.

Python PyArrow and Pandas validated all six Zstd streams and their SHA-256 hashes in 17.58 s. DuckDB independently counted every stream. Snappy's 10,000-snapshot read took 1.35 s. The isolated .NET CLI replayed all 301,000 depth observations in 70.61 s, one segment, 909,898 feature/event comparisons, including 6,900 event transitions and zero mismatches. Diagnostics are separately validated. These timings exclude unrelated CLI build time.

## Capacity estimates

The long fixture measured 41,956,060 bytes including local manifests, receipts and lock metadata, about 139.39 bytes/snapshot. Parquet reported 592,803,110 uncompressed column bytes, about 14.19× the final Parquet size. This synthetic book is repetitive. Rates below are decimal GB, using 22,500 regular-session seconds and the observed event mix.

| Updates/s | One session | 30 | 90 | 250 |
|---:|---:|---:|---:|---:|
| 100 | 0.31 | 9.41 | 28.23 | 78.41 |
| 500 | 1.57 | 47.04 | 141.13 | 392.03 |
| 1,000 | 3.14 | 94.09 | 282.26 | 784.06 |

Do not budget from these figures alone. Account for timestamp entropy, varying books, more transitions, filesystem allocation, staging, recovery margins and independent backups. The API measures bytes of files modified today in IST, a daily growth proxy. Estimated sessions remaining = (free bytes − minimum reserve) / projected session size. Disabled storage returns zero inventory and null projections without inspecting the configured drive.
