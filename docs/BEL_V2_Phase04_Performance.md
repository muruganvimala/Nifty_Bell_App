# BEL V2 Phase 4 · Synthetic performance

2026-12-27 IST · Local Release test host, no broker connection. Follow-up isolated run of the three SyntheticFlowBenchmark theory cases. Results describe synthetic offered loads, not maximum production throughput.

| Target snapshots/s | Frames | Processed/s | Dropped | OFI mean µs | OFI P95 µs | Process allocated MiB | Working set MiB | OFI errors |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 300 | 99.8 | 0 | 40.11 | 68.00 | 2.00 | 74.20 | 0 |
| 500 | 1500 | 497.3 | 0 | 31.11 | 51.20 | 8.96 | 77.70 | 0 |
| 1000 | 3000 | 991.2 | 0 | 51.60 | 72.70 | 17.87 | 76.75 | 0 |

The paced producer targets three seconds per case, varies both best sizes, uses deterministic NSE session timestamps and sends 379-byte synthetic frames through TrySubmit. Processing rate includes scheduling, the bounded queue, parser, depth and OFI work through final drain. Each case requires all snapshots and N−1 comparisons. The separate overflow test forces saturation at capacity one and checks baseline invalidation.

A Stopwatch wrapper measures only IBelOrderFlowService.Accept including normalization and rolling updates. P95 is nearest rank. This excludes transport, channel wait, depth decoding and UI delivery. Allocated bytes are process-wide GC allocation deltas, not retained memory. Working set is the test process at case end, including JIT, runner, fixtures and other process state. Cases ran in descending rate order. Scheduling jitter and GC affect results.

Run after a matching Release build with `dotnet test NseMcpApi.slnx -c Release --no-build --filter FullyQualifiedName~SyntheticFlowBenchmark --logger "console;verbosity=detailed"`. Pass the same BaseOutputPath as the build when using a temporary output directory.

## Limits

Six independent queues are capped at 30,000 comparisons each by default. Sums update incrementally, extrema use counted sorted sets. Rank matching is linear in visible levels. Processing shares the depth state lock. No hub or database I/O occurs under that lock. Readers request only the latest immutable results. The receive loop uses the existing bounded TryWrite path. Prolonged sustained rates above 100/s can exhaust a 300-second window at this cap, including boundary samples. Capacity loss suppresses the affected classification until the omitted point ages out.

These short runs do not establish long-window steady state, realistic market burst tolerance, entitlement, memory peaks, network delay, recovery rates or accuracy. Benchmark complete sessions and instrument contention before production use.
