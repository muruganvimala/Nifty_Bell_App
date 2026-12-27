# BEL V2 Phase 5A · Physical Parquet archive

**OFFLINE_VERIFIED · LIVE_VALIDATION_PENDING** · 2026-12-27 IST. Additional subphase after Phase 5. Phases 6–15 retain their original numbers. No Phase 6 implementation.

[Schema](BEL_V2_Phase05A_ArchiveSchema.md) · [Benchmark](BEL_V2_Phase05A_StorageBenchmark.md) · [Recovery](BEL_V2_Phase05A_ArchiveRecovery.md) · [Replay](BEL_V2_Phase05A_ReplayGuide.md) · [Capture prerequisites](BEL_V2_Phase05A_LiveCaptureGuide.md)

## Audit and architecture

The prior IMarketDepthArchive exposed only a depth append contract. InMemoryMarketDepthSnapshotStore kept the latest book. MarketDepthRollingWindow and OrderFlowStatisticsService retained limited raw histories. LiquidityStatistics used completed seconds and LiquidityEvents kept current and terminal states. No physical writer was active. IMarketDataArchive now extends that contract to admit aligned measurement envelopes. Phase 3–5 calculations remain on the existing ordered reader.

```mermaid
flowchart TD
  WS[Existing BEL socket] --> D[Bounded depth channel]
  WS --> C[Unchanged Mode 2 candle pipeline]
  D --> V[Single reader validates Mode 3]
  V --> O[OBI, OFI and liquidity in order]
  O --> H[Existing UI sampling]
  O --> A[Archive TryWrite]
  A --> Q[Separate bounded archive queue]
  Q --> W[Background batch and rotation]
  W --> P[Six independent Parquet datasets]
  P --> M[Receipts and manifests]
  M --> R[Offline CLI and Python research]
  M --> S[Read-only diagnostics]
```

No additional socket, provider login, competing depth reader or disk I/O on the receive path. Snapshot and feature IDs are assigned together. LiquidityEvents captures state or severity changes before UI sampling. Diagnostics capture discontinuities independently. Existing candle accumulation, NO_TRADE, model and journal decisions have no dependency on archive success.

## Library selection

Both [Parquet.Net](https://www.nuget.org/packages/Parquet.Net/6.1.0) and [ParquetSharp](https://www.nuget.org/packages/ParquetSharp/26.0.0) support net8.0. [ParquetSharp](https://github.com/G-Research/ParquetSharp) wraps native Apache Parquet C++ and would require deployment checks for native binaries. [Parquet.Net](https://github.com/aloneguid/parquet-dotnet) provides managed typed serialization, reader metadata and the two required codecs. Infrastructure pins Parquet.Net 6.1.0. Its net8 package references CommunityToolkit.HighPerformance 8.4.2, K4os.Compression.LZ4 1.3.8, Microsoft.IO.RecyclableMemoryStream 3.0.1, Snappier 1.3.1 and ZstdSharp.Port 0.8.8. Chosen for deployment simplicity and measured interoperability. No comparative performance claim about ParquetSharp. Python research dependencies are listed separately, outside serving requirements.

## Paths and configuration

Root / capture mode / BEL / year=YYYY / month=MM / day=DD / dataset / session GUID / part-GUID.parquet. The per-session folder avoids shared mutable inventories. The writer uses an exclusive per-session lease. Synthetic test roots use per-run GUID directories under the OS temporary bel-5a-tests directory. The CLI is read-only. Keep all archives outside source control. Absolute roots, explicit modes, exact dataset names, generated IDs, link checks and strict part filenames limit path traversal. Use a trusted directory with no untrusted writers.

BelV2:Archive defaults in Development use D:\MarketDataArchive, Enabled false, BatchSize and MaxRowsPerFile 5000, FlushIntervalSeconds 10, ChannelCapacity 50000, MinimumFreeDiskGB 5, DrainSeconds 30, EstimatedUpdatesPerSecond 100, Compression Zstd. EnableDepthArchive, EnableOrderBookArchive, EnableOrderFlowArchive, EnableLiquidityArchive and EnableEventArchive default true behind the disabled master switch. Diagnostics are always included when capturing. Automatic deletion is rejected. Legacy MarketDepth.EnableRawArchive must remain false. The API only accepts live mode, while tests explicitly configure synthetic mode. Disabled operations never open a writer.

## HTTP verification

Development Kestrel was started on loopback with all live collectors, depth, flow, liquidity and archive disabled and then stopped. Swagger returned 26 BEL V2 paths. All six GET routes under /api/bel/v2/archive returned HTTP 200.

| Route | Actual disabled result |
|---|---|
| /status | enabled false, writerStatus DISABLED, counts zero |
| /health | zero backlog, no missing ranges, null last successful write |
| /coverage | [] |
| /sessions | [] |
| /statistics | zero inventory and null projections. Disabled availableBytes 0 means disk not sampled. |
| /integrity | null last verification, zero reported problems |

Enabled inventory exposes session metadata and counts only. No filesystem arguments, private paths or delete routes. All 20 prior V2 endpoints, latest NIFTY FiveMinute and BEL OneMinute candles, NIFTY and BEL history, and paper signals, performance and coverage returned 200. Paper latest returned 204 on the empty journal. No HTTP 500.

## Verification

- dotnet restore NseMcpApi.slnx with NuGet audit enabled, dotnet build NseMcpApi.slnx --configuration Release --no-restore and dotnet test NseMcpApi.slnx -c Release --no-build. Temporary BaseOutputPath protected tracked binaries. Release build zero warnings and errors. All 243 tests passed, including the 223 earlier cases, SQL compatibility, pre-existing isolated rehearsal, EF snapshot consistency, codec and checksum tests, restart registration, partial quarantine, disk refusal, write failure, overflow, duplicate and date boundaries, replay comparisons and real file benchmarks. CLI built separately with zero warnings and errors.
- Python 3.12.10, PyArrow 27.0.0, Pandas 3.1.2, DuckDB 2.0.1. Full pytest tests integration_tests passed 432 tests plus 163 subtests, with BEL_FIXTURE pointing to a synthetic archive. Three reader tests also passed from the project virtual environment. Both codecs were read on disk. No existing production model training or replacement.
- NuGet transitive vulnerability scan completed successfully. No new findings for the API or three core projects. [SEC-05](BEL_V2_Phase05_Liquidity.md#open-issue-sec-05--test-dependency-maintenance) remains open for test-only System.Net.Http 4.3.0 and System.Text.RegularExpressions 4.3.0. No warning suppression.
- SQL Express NiftyMarketData before and after had 82,228 market candles, 12 predictions, zero paper signals and six migrations. No migration generated or applied. SHA-256 comparisons across 218 files under Python data and models showed zero differences. The five serving artifacts matched the Phase 1 baseline. No order, authenticated request, live connection or change to Angular or feature schemas.

## Files

New backend/NiftyPrediction.Domain/Archive.cs and backend/NiftyPrediction.Application/Archive.cs. Infrastructure ArchiveMapping.cs, ArchiveRecoveryService.cs, ArchiveReplay.cs, BelMarketDataArchiveService.cs, ParquetArchiveBackgroundWorker.cs and ParquetFiles.cs. Tests BelArchiveTests.cs and BelArchiveBenchmark.cs. API nifty/Controllers/BelArchiveController.cs. CLI tools/BelArchiveReplay with project, program and local ignore. Python src/bel_v2 package, research requirements and tests/test_bel_v2_archive.py.

Modified Application MarketDepth.cs, OrderFlow.cs, Liquidity.cs, LiquidityEvents.cs and BelLiquidityDetectionService.cs, Infrastructure project and BelMarketDepthService.cs, Tests BelLiquidityBenchmark.cs, nifty/Program.cs and nifty/appsettings.Development.json. Six Phase05A reports, tracker and roadmap. Existing uncommitted work preserved.
