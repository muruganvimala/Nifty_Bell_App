# BEL V2 Phase 5 · Synthetic capacity and latency

2026-12-27 IST. Release test host. Isolated rerun of the four LiquidityBenchmark cases, separate from the complete test suite. Synthetic BEL Mode 3 packets traverse the existing bounded channel, parser, OBI, OFI and liquidity engine. No provider, network, model, SQL writes or SignalR workload. Results are not production capacity estimates.

| Input/s | Clock | Inputs | Wall s | Processed/s | Liquidity mean µs | P95 µs | P99 µs | Allocated MiB/s | Heap start/end MiB | RSS MiB |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | paced | 300 | 3.013 | 99.6 | 32.97 | 63.90 | 148.00 | 0.92 | 21.73 / 24.49 | 96.95 |
| 500 | paced | 1,500 | 3.003 | 499.5 | 45.64 | 89.80 | 155.00 | 4.35 | 6.80 / 9.15 | 75.48 |
| 1,000 | paced | 3,000 | 3.022 | 992.6 | 15.09 | 33.90 | 66.10 | 8.12 | 24.54 / 25.48 | 97.96 |
| 1,000 | virtual 301 s | 301,000 | 16.982 | 17,725.0 | 13.43 | 20.30 | 48.30 | 128.07 | 11.50 / 21.64 | 96.81 |

Zero dropped writes, processing errors, discontinuities and duplicate alerts across all cases. The oscillating-size workload intentionally produced no qualifying events. The separate persistent-loss test exercised repeated alerts and asserted a single stable ID per family. The overflow test deliberately filled a one-slot channel outside the benchmark.

Real throughput is frame count / elapsed time including producer, channel and drain. Latency is the incremental detector Accept call only, with nearest-rank percentiles. Allocation rate uses total process allocations / wall seconds. Heap samples and working set include test infrastructure and are neither isolated retained bytes nor peak memory. Warm-up and scheduling affect comparisons. The benchmark advances virtual processing time to the end of each 500-frame batch and waits for drain before advancing again. Receipt timestamps remain 1 ms apart. This tests full-horizon correctness without claiming five minutes of wall-clock operation.

## Coverage

The short runs covered two complete seconds (0.67% of 300 s). In the sustained replay all six liquidity windows reached 100% occupied-second coverage. The 300-second window accounted for 300,000 preceding observations spanning 299.999 s, excluding the current second. One shared queue of at most 300 closed buckets plus the open bucket retains sums, counts, extrema and times. Retired observations age out of the longest horizon. Capacity does not depend on the packet rate. No interpolation. One packet and a thousand packets in a second contribute one occupied second each, so this cannot establish completeness of exchange events.

Phase 3 evicted 271,000 older raw points. Phase 4 retained only 10% of the 300-second interval and explicitly flagged CAPACITY_EVICTION. The new statistics do not repair those raw histories. Liquidity uses current OBI, current aligned OFI and its own bounded baselines. Do not treat all three histories as complete.

[Phase 4](BEL_V2_Phase04_Performance.md) paced throughput was 99.8 / 497.3 / 991.2 snapshots/s. The new paced results track the same offered rates. Phase 4 measured just OFI processing and Phase 5 measures just liquidity processing, so their latencies cannot establish an end-to-end improvement. Production work still requires full-session GC, queue residence, clock drift, health under genuine bursts, long-window retention and client load testing.

Reproduce with a matching Release build and `dotnet test NseMcpApi.slnx -c Release --no-build --filter FullyQualifiedName~LiquidityBenchmark --logger "console;verbosity=detailed"`. Supply the same BaseOutputPath as the build if using temporary binaries.
