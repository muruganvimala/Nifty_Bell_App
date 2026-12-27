# Phase 6A · Health and reliability

Use GET http://127.0.0.1:5193/api/bel/v2/system/status or the same path via port 4200. Angular's dev proxy routes BEL V2 to the .NET host. The existing dashboard is unchanged. No Phase 14 view was added. The endpoint is read-only and reports in-process observations without account identifiers, authentication tokens or connection strings.

ObservationMonitor runs inside the application on a five-second delay between checks. Python health calls execute concurrently with at most three attempts each, three-second timeout and 250/500 ms backoff. SQL checks use EF connectivity and session reads. Storage scans run at most once a minute plus shutdown. A slow probe may delay the next sample. Inspect checkedUtc.

| State | Interpretation |
|---|---|
| STARTING | First checks outstanding |
| HEALTHY | Core services available and required active feeds fresh, or healthy offline mode |
| DEGRADED | Dependency, quality, storage, freshness or processing problem |
| MARKET_CLOSED | Healthy approved host outside regular hours |
| UNAVAILABLE | No reliable observation, e.g. no connected authenticated socket |
| STOPPED | Final report state or launcher cannot reach API |

Feed pulses expose connection state, last accepted tick, uptime, queue losses and reconnects. SESSION_OBTAINED is inferred from a connected authenticated socket. No token introspection or extra authentication request. SignalR reports mapped hub and client count, not proof of client delivery. Sampled CPU is process time divided by wall time and processor count. Process RSS, peak bytes and report-drive free bytes are included. Archive storage exposes disk availability, compression and daily growth by local file modification date.

Inspect depth age, accepted books, sequence gaps and resets, OFI comparisons and feature availability, liquidity event counts, NFO planned subscriptions, dropped or rejected records, fresh legs versus all listed legs and presence of absolute OI. A partial chain cannot establish full-market PCR. NFO OI freshness is measured at packet time. IV stays absent without qualified provider fields. Collector clocks older than 30 seconds fail freshness. Coverage marks missing or invalid slots, allowing 15 seconds after completion for health checks. An active-session partial start can therefore stay degraded. Missing observations are never synthesized.

The paper queue and five-minute prediction recorder retain existing deduplication and thresholds. A session cutoff restricts the sockets even without an attending operator. Existing transport reconnects continue inside the session with capped delays. Do not ignore repeated authentication failures, uncorrelated provider errors, queue growth, write failures or sustained reconnects. Stop and review rather than retrying a denied subscription. The monitor does not repair a broker entitlement or automatically restart a crashed host.

## Offline verification

Historical launch and reuse succeeded for all five services. Both GET / and all 38 Swagger paths returned 200 including the 37 existing routes. The proxied status was HEALTHY, depth and archive DISABLED, and authentication UNAVAILABLE. Stop left no listeners on the five ports and all ten unrelated .NET processes survived the final Historical check. VerifyBindingOnly exercised depth, NFO and archive with a plan of 30 and returned before starting a host. Missing persistence authorization was rejected.

A synthetic session used real tick aggregation, an isolated EF InMemory context, the depth/OFI/liquidity pipeline and the physical synthetic Parquet worker. It verified a timestamped JSON report, partial coverage and no pending writes. An intentionally blocked writer on a separate synthetic archive reached its one-second deadline, counted one failed envelope and reported DEGRADED. This deliberate fault is separate from the successful soak test.

## Sustained synthetic archive run

The existing accelerated 301-second market trace at 1,000 packets per simulated second ran in 83.807 seconds wall time. It is shorter than a trading session. Zstandard produced 262 files totalling 41,766,972 bytes with 14.19x measured compression. The worker accepted and wrote 301,002 envelopes including two diagnostics, with zero dropped, failed or pending. Peak queue occupancy was 60%. Outputs contained 301,000 depth and 301,000 order-book rows, 300,999 each for OFI and liquidity, and 6,900 event rows. File-write p95 was 565.95 ms.

Whole test-host working set in MiB at start and each 50,000 packets was 326, 599, 627, 700, 687, 699 and 800. Process lifetime peak reached 824.7 MiB, above the previous 714 MiB reference. It ended this run at 575.9 MiB. The no-archive run sampled 205, 210, 230, 270, 277, 288 and 323 MiB. These measurements include test framework and earlier allocations. They do not prove a memory plateau or a leak. Repeat with full-session production rates, a fixed memory budget, derivative legs and slow storage before unattended live archival.

Replay also started all five services with HEALTHY status and disabled depth and archive. All five service identity checks passed and shutdown removed the managed listeners. The synthetic deadline fault is intentionally independent of the successful soak.

## SEC-05

The original test-only xUnit 2.5.3 dependency brought NETStandard.Library 1.6.1 and vulnerable System.Net.Http and System.Text.RegularExpressions 4.3.0. [HTTP advisory](https://github.com/advisories/GHSA-7jgj-8wvc-jh57) lists 4.3.4 as patched. [Regex advisory](https://github.com/advisories/GHSA-cmhx-cq75-c4mj) lists 4.3.1. Updating only xunit to 2.9.2 removed the affected paths. Three assertions use the equivalent predicate overload required by the newer analyzer. No suppression, runtime dependency change or unrelated upgrade. NuGet restore with audit mode all and dotnet list NseMcpApi.slnx package --vulnerable --include-transitive --no-restore returned no known vulnerable packages for all five projects.
