# December 31 urgent live recovery

**PARTIAL / LIVE_VALIDATION_PENDING / REVIEW_REQUIRED / RESEARCH_ONLY / NO_TRADE**, checked through 11:48 IST, 2026-12-31.

| Component | Result | Actual evidence |
|---|---|---|
| Preserve collection | PASS | Same API start 09:43:54.897 IST. BEL/NIFTY connected, zero reconnects/drops. No services restarted. |
| Identify BEL gaps | PASS | 29 absent starts 09:15–09:43, plus Sparse 09:44 with NULL volume and seven ticks. Thirty ineligible slots, not thirty absent records. |
| Historical recovery | FAIL | First approved BEL historical call returned HTTP 403/HISTORICAL_HTTP_ERROR. Stopped without retry or the other three requests. Zero SQL inserts/updates. |
| Clock recovery | FAIL | Resync denied with 0x80070005; user confirmed administrator access was unavailable. NTP samples still showed Windows approximately 330 ms behind; last successful sync 10:43:36. |
| OBI/spread UI | PASS | Browser displayed actual L1 0.6824, L3 0.8831, L5 0.7986, weighted 0.8182, spread 0.05, independently of ML. |
| OFI/liquidity | PARTIAL | 2,324 comparisons, 1,351 resets and two liquidity events. Clock rejection still interrupts continuity. |
| Five frozen V3 models | FAIL for live eligibility | 615 archived observations, all unavailable, zero scored. All 123 feature rows rejected GAP_OR_INVALID_SESSION_PREFIX. |
| Ten-target minute observer | OFFLINE_VERIFIED, deployment pending | Implemented and tested separately authorized observer. New code is not loaded in running API/Python processes; no new live probability or delivery success claimed. |
| Protected artifacts | PASS for verified releases | Full pinned R02/source verification, 237,950 rows; SEL five plans and MINUTE ten plans/artifacts verified. Captured protected manifest hashes unchanged. |

Evidence: `output/Dec31_Urgent_Recovery/evidence-060659.json`, `evidence-061742.json`, and `browser.json`. Final capture at 11:47:41 IST includes a slightly earlier cached system sample. Depth accepted 3,676, rejected 2,265, all rejections INVALID_EXCHANGE_CLOCK. Archive envelope writes 12,938, zero drops. Growing counters reflect ongoing collection, not a controlled improvement benchmark.

## Missing timestamps and startup

BEL ineligible starts, IST:

`09:15 09:16 09:17 09:18 09:19 09:20 09:21 09:22 09:23 09:24 09:25 09:26 09:27 09:28 09:29 09:30 09:31 09:32 09:33 09:34 09:35 09:36 09:37 09:38 09:39 09:40 09:41 09:42 09:43 09:44`.

The current capture started 09:43:54.897; first BEL minute 09:44. Its missing cumulative-volume baseline correctly produces NULL volume. Treating the first cumulative total as minute volume would fabricate quantity. No volume or quality relaxation was made.

Missing BEL/NIFTY/BANKNIFTY/PSE five-minute starts: `09:15 09:20 09:25 09:30 09:35 09:40`. Each context series has 24 later rows through 11:40 at the final SQL capture. BEL has 123 minute rows through 11:46, one Sparse/NULL-volume row and 122 later measured-volume rows. Index NULL volume remains legitimate. DEFENCE is not required by these frozen feature profiles.

Only one December 31 archive session was found; it cannot supply the earlier opening interval. Both read-only SQL captures contain identical opening projections. Original projections are also preserved in the authorized raw-response archive, `dec31-opening-recovery/original-projections.json`, with failure metadata in `stopped.json`.

The last inspected scheduled-task execution was 09:47:39, result 1, outside the wrapper's approved 08:55–09:15 start window. Its date and permission flags are present. Pre-launch checks previously threw before creating logs; no December 31 wrapper log was retained. The initial scheduled failure cannot be determined conclusively from absent logs. New early checkpoints record explicit timing/ownership failure codes. No task was created, rerun or altered.

## Recovery attempt and diagnostics

The bounded tool reuses existing secure configuration, authentication, dynamic resolution, historical parser, rate limiter and raw archive. Approval covers four single-attempt calls and at most 54 projections: 30 BEL minutes, 18 context bars and six complete BEL rollups. Valid rows are preserved; corrections require complete validated provider responses and a serializable transaction. Actual recovery availability is recorded separately.

Authentication and instrument resolution completed before the first historical HTTP 403. Retained diagnostics cannot distinguish entitlement, WAF or account-wide throttling. No successful historical response was received, no SQL transaction applied, and no repeated probe was made. A repeat-attempt guard prevents accidentally reusing this authorization. The standalone SQL query also needed explicit symbol predicates for the existing SQL compatibility level; no database setting was changed.

Resolve provider access and obtain separate retry authorization before another attempt. Earlier observations/predictions remain unchanged and cannot become prospective evidence through late recovery.

## Implemented corrections

- Order-book status and values now share timestamp freshness checks. Order-flow refresh is one second without cancelling an active request. Stale data stays labelled stale and hidden.
- Fixed minute-result matching against the ticking browser clock. Live results use a bounded completed-minute freshness window; replay still requires the exact as-of timestamp.
- Added default-disabled `BelMinuteLiveWorker`, using finalized feature publication, a bounded channel, existing archive and SignalR. Status/latest routes: `/api/bel/v3/minute-research/observation/status` and `/latest`. Event: `BelV3MinuteResearchDecision`.
- Explicit one-day authorization requires .NET `BelV3:Minute:ApprovedDay` and Python `BEL_V3_MINUTE_APPROVED_DAY`. Live source, schema, R02 C-profile, availability/session clocks, ten target hashes, ordered inputs and probability ranges remain enforced. No classifier or threshold changes.
- Pinned minute manifest: `bb1e204c71c3132ffe5056e9b2807e3697f9da5db069d620533dce14015d10a8`. Separate versioned dataset: `bel_v3_minute_decisions`. Same-day restart requires review. Missing/unverified research artifacts disable this worker without stopping collectors.
- Angular consumes the new event/latest route, rejects future/stale/replay provenance in Live mode and preserves horizon isolation. Generic event refresh no longer clears a minute result immediately after delivery.

No API/Python restart was used. It cannot replace the missing full-session prefix, would introduce another discontinuity, and activates the existing five-plan same-day review safeguard. New observer deployment, actual live delivery and subsequent outcome evaluation remain pending. No permission or freshness check was bypassed.

## Files and tests

.NET: `nifty/Hubs/BelMinuteLiveWorker.cs`, `BelFeaturePublisher.cs`, `nifty/Program.cs`, `Infrastructure/ParquetFiles.cs`, `Tests/BelV3ObservationTests.cs`, `tools/BelHistoricalPilot/OpeningRecovery.cs`, its `Program.cs`, `Invoke-BelObservationDay.ps1`.

Python/Angular: `src/bel_v2/experiments/minute_api.py`, `src/bel_v2/archive_reader.py`, `tests/test_bel_minute_extension.py`, `bel-intelligence.component.ts/.html`, `bel-intelligence.spec.ts`, `market-feed.service.ts`.

- Isolated .NET Release compilation passed. Related V3/microstructure/OFI/liquidity tests: **20 passed**. New minute eligibility/archive/failure-isolation tests: **3 passed**.
- Python minute/microstructure/V3-observation/archive: **20 passed, 2 skipped**, one existing TestClient deprecation warning. Trusted minute model inference was exercised offline.
- Angular complete suite: **48 passed**. Final affected-component checks: **10 passed**. Final production build passed. An earlier concurrent run had two unrelated timeouts; limiting workers resolved them without changing assertions.
- Wrapper syntax: zero parser errors. Whitespace checks passed. No migration files changed.
- Full R02/source and SEL/MINUTE integrity verification passed. Opening SQL values and captured manifest hashes unchanged. Overall SQL totals legitimately increase from ongoing live collection; an unchanged total is not claimed.

Screenshots: [one-minute unavailable](../output/Dec31_Urgent_Recovery/live-one-minute-blocked.png), [fresh order book](../output/Dec31_Urgent_Recovery/live-order-book-freshness.png). These are actual captures after UI corrections. No pre-change screenshot was captured; 11:18 baseline counters were supplied by the user.

Administrator clock synchronization and provider historical access remain blockers. Missing observations cannot be interpolated, omitted from frozen full-session calculations or assigned earlier availability. **Eligible live 1m/3m/5m predictions are not restored.** Maintain session review/exclusion, RESEARCH_ONLY and NO_TRADE. No orders, retraining, threshold changes, migrations or service restarts.

## Continuation — December 31, 12:07 IST

**BLOCKED pending registered-IP confirmation and single-attempt authorization.** No further authenticated provider request, SQL repair, settings change or service restart was executed in this continuation.

- Windows Time now reports a successful synchronization at **11:54:59**, Last Sync Error 0. Its own verbose phase offset remains **+0.2685496 seconds**. Independent samples were Windows NTP +272–280 ms and Google NTP +284–287 ms. Service synchronization passes; timestamp accuracy still requires review. Administrator token is false. Strict future-timestamp rejection remains intact.
- A read-only outbound IPv4 check found **configured public-IP header differs from observed outbound IPv4**. Neither address was printed or stored in the diagnostic report. All four credentials are present. Evidence: `output/Dec31_Urgent_Recovery/network-preflight.json`. This is a confirmed configuration/routing mismatch, **not proof of the earlier 403 cause**. Account-registered IP cannot be inferred from local files. Await the operator's registered-network confirmation before changing a header or making another broker request.
- The configured production host, endpoint path and header names match the [official SmartAPI Python SDK](https://github.com/angel-one/smartapi-python/blob/main/SmartApi/smartConnect.py). No alternate host was selected. A [provider moderator describes historical throttling during market hours](https://smartapi.angelone.in/smartapi/forum/topic/5709/http-403-forbidden-error-on-historical-data-api-getcandledata/2); that general statement does not establish this account's error.
- Confirmed diagnostics defects corrected: non-JSON errors were discarded, and `exceeding access rate` was not recognized as an explicit throttle phrase. JSON messages remain redacted. HTML/plaintext diagnostics retain only known provider phrases, response kind, SHA-256 and elapsed duration, never arbitrary reflected body/headers. The earlier response body cannot be recovered retrospectively.
- The approved retry/diagnostic tool uses `maximumAttempts=1`, matching-IPv4 preflight, separate attempt markers and unchanged original backups. Diagnostic-only mode returns before SQL writes. A separately approved repair can reuse its hashed/provenance-validated BEL response and request only the three remaining context ranges. No automatic 403 retry is permitted. These paths were **prepared and built, not executed**.

Actual 12:05:32 SQL/API capture: `evidence-063533.json` in the same evidence directory. BEL 141 minute rows, one Sparse/NULL-volume opening row, 140 subsequent measured-volume rows through 12:04. BEL/NIFTY/BANKNIFTY/PSE have 28 later five-minute rows each through 12:00. The original 29 absent minutes, invalid 09:44 and six opening five-minute buckets remain unchanged. All 141 feature rows still reject `GAP_OR_INVALID_SESSION_PREFIX`; 705 five-plan observations, zero scored.

Depth accepted 4,240, rejected 2,552 for `INVALID_EXCHANGE_CLOCK`; OFI 2,704 comparisons/1,535 resets, liquidity two events. Thus processing exists but continuous-window availability remains impaired. Derivatives are **disabled by the current manual startup profile**: futures=false, options=false, planned subscriptions=0, packets=0. Their missing values do not prove an entitlement failure. No new derivatives subscriptions or Greeks calls were made.

The controlled restart remains unused. Opening repair and a valid feature prefix must be verified first. A same-day API restart also invokes the existing five-plan review safeguard and introduces a new collector continuity boundary; neither safeguard may be bypassed to obtain probabilities. The prepared ten-target observer is still not loaded in the running services. No actual new live 1m/3m/5m success is claimed.

Changed this continuation: `Infrastructure/SmartApiHistoricalCandleClient.cs`, `SmartApiOptions.cs`, `SmartApiOptionsConfiguration.cs`, `Tests/SmartApiTests.cs`, and existing `tools/BelHistoricalPilot/Program.cs` / `OpeningRecovery.cs`. **49 SmartAPI regression tests passed**. Final isolated tool Release build: **0 warnings, 0 errors**. Whitespace checks passed. Python/Angular/model code and frozen thresholds were not changed in this continuation. Original projections and protected manifest hashes remain unchanged; authorized collectors continue adding later data. Maintain REVIEW_REQUIRED / RESEARCH_ONLY / NO_TRADE.
## Post-close recovery — December 31, 20:20 IST

**RECOVERY BLOCKED / RETROSPECTIVE ONLY / REVIEW_REQUIRED / RESEARCH_ONLY / NO_TRADE.** The requested bounded broker diagnostic is authorized but has not been sent: the configured public-IP header still differs from the .NET-observed outbound IPv4, and account registration remains unverified. The local IP matches an adapter; neither HTTP destination has an explicit proxy endpoint selected. No header or User Secret was changed, no broker requests or orders were made, and no SQL correction was executed. Registered-IP confirmation remains necessary; never spoof a header to pass an account restriction.

### Coverage before / after

| Series | Expected full session | Stored before / after | Absent | Invalid |
|---|---:|---:|---:|---:|
| BEL 1m | 375 | 247 / 247 | 128 | One 09:44 NULL-volume/Sparse row |
| BEL 5m | 75 | 49 / 49 | 26 | 0 among stored bars |
| NIFTY 5m | 75 | 49 / 49 | 26 | 0 among stored bars |
| BANKNIFTY 5m | 75 | 49 / 49 | 26 | 0 among stored bars |
| PSE 5m | 75 | 49 / 49 | 26 | 0 among stored bars |

The BEL minute gaps include 29 opening starts and 99 closing-tail starts; the invalid 09:44 row also requires authoritative repair. Each five-minute series lacks six opening and twenty closing-tail bars. Today's SQL total remains 690 (including out-of-scope NIFTY 1m). Existing rows have zero duplicate groups, invalid OHLC, incomplete flags, non-UTC offsets or out-of-session starts. All **49/49 stored BEL five-minute OHLCV aggregates exactly match** their one-minute inputs. The original opening row IDs, prices, quality and NULL volume are unchanged. All 15 selected frozen model hashes verified.

Evidence: `output/Dec31_Urgent_Recovery/postclose-validation-2009.json`; `output/Dec31_PostClose_Recovery/coverage-before-after.json`.

### Corrected missing-only infrastructure

The existing dry-run endpoint incorrectly passed stored live candles to the strict provider-response validator, which accepts HistoricalValidated only. It therefore reported **675** missing slots. Added `HistoricalCandleQualityValidator.ExistingValidStarts` for persisted coverage, reused in `HistoricalBackfill.cs` and `MarketCollectorController.cs`. Valid finalized Observed minute bars and Complete/HistoricalValidated bars are preserved; unknown/Sparse/incomplete/duplicate/invalid rows remain ineligible. Incoming provider validation remains unchanged and strict, and no stored quality is relabelled.

After tests, only the offline API was gracefully reloaded. All other services were reused; collectors remain stopped and archive writing disabled. Actual dry-run HTTP 200 now reports **155 BEL + 78 context = 233 missing/invalid slots**, five planned instrument/interval chunks and zero unverified dates. These include the invalid existing minute, so a repair must preserve its backup/provenance rather than merely skip it as a duplicate. This plan was **not executed**. Files: `missing-only-plan-before-fix.json` and `missing-only-plan.json` in `output/Dec31_PostClose_Recovery`.

### Archive shutdown and retrospective replay

All 15 original December 31 manifests still say WRITING. No original active writer holds the exclusive session lock, and the current application runs Historical mode with both collectors STOPPED. This indicates an unclean prior close; graceful drain of that original process cannot be claimed.

The normal replay tool refused those original manifests. A separate **INCOMPLETE forensic snapshot** was created under `output/Dec31_PostClose_Recovery/forensic_source`, retaining source timestamps, sequences and data. All **9,937 listed Parquet parts** passed SHA-256 checks; no unlisted Parquet parts were found. Original manifests remained byte-identical. No original file was moved, rewritten or marked complete.

Existing retrospective replay over that snapshot produced: **8,259 depth snapshots, 5,705 OFI comparisons, 2,553 OFI resets, 12 liquidity events and 55 transitions**. Derivatives were unavailable: no genuine futures/options datasets exist in this capture. Replay reports Mismatches=0, but original-value Comparisons=0 in retrospective mode, so this is **not** a claim of original-value parity or prospective validation. Evidence: `forensic-provenance.json` and `archive-replay.json` in the post-close output directory.

### Feature/prediction and browser verification

Actual offline API session requests both returned HTTP 200. The five-plan replay returned **375 timestamps / 1,875 unavailable decisions**, all GAP_OR_INVALID_SESSION_PREFIX. The minute replay returned **375 unavailable batches**, all INVALID_FEATURE_CLOCKS, **zero scored targets**. These feature timestamps are an unavailable grid, not fabricated market candles. No missing volume, prices or features were filled. No actual eligible inference probability was produced; historical repair is still required first.

Historical and Replay dashboard views were tested using actual December 31 SQL candles at 13:45 IST. Both show NO_TRADE and the unavailable input state. Screenshots: [Historical](../output/Dec31_Urgent_Recovery/postclose-historical.png), [Replay](../output/Dec31_Urgent_Recovery/postclose-replay.png). API bodies and summaries are `postclose-prediction-replay.json` and `postclose-prediction-summary.json` in the urgent-recovery output directory. All outputs are **RETROSPECTIVE**, excluded from original prospective predictions and qualification.

### Verification and remaining steps

- Current .NET regression selection: **74 passed**; Release build completed. Includes stored live coverage, duplicate rejection, unchanged quality and unchanged strict incoming-provider validation.
- Python relevant suites: **21 passed, 2 skipped**, one existing TestClient deprecation warning.
- Actual browser checks: Historical and Replay passed. No Angular source change or Angular rebuild was needed in this post-close task.
- No models, datasets, feature ordering, thresholds, migrations or original observations were changed. No predictions were added to the original prospective journal.

Next: confirm registered IP/network, make the single authorized diagnostic with no 403 retry, then execute the corrected missing-only/checkpoint recovery with audited invalid-row repair and real availability timestamps. Revalidate the complete 375/75 grids and all cross-interval OHLCV before recomputing eligible research scores. The current session remains incomplete and REVIEW_REQUIRED; neither data recovery nor prediction recovery is marked complete.