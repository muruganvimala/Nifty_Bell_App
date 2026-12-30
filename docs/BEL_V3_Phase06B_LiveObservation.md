# BEL V3 Phase 6B — One supervised live research session

2026-12-29 preflight | **Scheduled for 2026-12-30 | LIVE_VALIDATION_PENDING | RESEARCH_ONLY | NO_TRADE**

The user explicitly authorized one supervised session, then confirmed NSE and NFO permissions, registered static IP and private archival. No real trading, retraining, threshold changes or production model activation are authorized. The one-shot run uses the existing V2/V3 launcher and independent post-close evaluator.

## Preflight results

| Check | Actual result |
|---|---|
| Verified next date | Wednesday December 30, 2026, `cas2` in the central effective-dated calendar; cash/index continuous 09:15–15:30 IST, BEL stock derivatives 09:15–15:45 IST. Closing auction separately excluded. |
| SQL Express | `NiftyMarketData` verified through existing application historical preflight; six migrations, 498,296 candles before observation. |
| Credential configuration | All seven SmartAPI fields present; TOTP configuration valid. No values printed. |
| Provider login | Successful preflight logins, JWT and feed token present; HTTP 200 profile. Expiry Dec 30 00:00 IST, so the launcher will obtain a fresh session on the approved date. |
| Exchange segments | Initial profile parser expected NSE/NFO literal codes and reported false; corrected account profile format check verified `NSE_CM` and `NSE_FO` (both enabled). Account-level exchange eligibility is confirmed; actual live feed entitlement and quote field availability must be measured during the run. No live subscriptions were used during preflight. |
| Data rights and static IP | Owner confirmed registered IP and private NSE/NFO archival permission; public SmartAPI guidance permits personal research use and requires static IP. No redistribution authorized. |
| Archive path | Created `D:\MarketDataArchive`, confirmed non-reparse directory, empty, successful create/flush/delete-on-close write probe; 207.86 GiB free. Runtime preflight will recheck capacity and access. |
| Windows Time | **Pending correction.** Leap Indicator 3 (unsynchronized); read-only NTP samples showed about +0.60 seconds relative to time.windows.com. Ordinary resync was denied (0x80070005). User confirmed they will synchronize Windows time before startup. The existing launcher requires synchronized time and aborts before provider connections if the check fails. No time-gate bypass. |
| Python | CAL01 verified 71 plans/138 pinned model files; V3 verified all five `SEL-R02-01` plans with NO_TRADE and activation false. |
| Angular | Actual `npm run build` production build succeeded; 341.53 kB initial total. Existing launcher dependencies verified. |
| .NET | Existing launcher built Release API and completed historical check-only preflight; no API host or live collector started. |
| Protected artifacts | 955 data files digest `d35a2a55ac2c0dceb2ae1c3eb986ef8730053d8c43c9594395092c2a81bcdc9e`; 11,555 model files digest `83b41daab9445cdaf128c7d470768474d135377ff1b419a9eb822a4126cda895`. Same Phase 6A baseline. Pre-session candle digest `6c18932c7d66aaf1f1efc9ef00b1db21b10992d376c7185626ad0bba15609d59`. |

Official schedule and capability evidence: [NSE 2026 holiday circular](https://nsearchives.nseindia.com/content/circulars/CMTR71775.pdf), [NSE CAS 2.0 timings](https://betanseapi.nseindia.com/static/products-services/closing-auction-session), [NSE revised derivative timings FAQ](https://nsearchives.nseindia.com/web/mediaattachment/2026-11/FAQs_for_CM_and_FO_FOR_CAS_2.0_20261109152618.pdf), [SmartAPI profile/stream documentation](https://smartapi.angelone.in/docs), [SmartAPI personal-use/static-IP clarification](https://smartapi.angelone.in/smartapi/forum/topic/5733/use-of-static-api/4?lang=en-GB). The documented three sockets/client and 1,000 subscriptions/socket do not establish account-wide current usage; the launcher plans two sockets and at most 30 token-mode slots. No other local launcher state or listening application ports were found. Keep other SmartAPI clients within authorized limits.

## One-shot execution registered

Windows Scheduled Task `BEL-Research-2026-12-30` was registered through the existing `Invoke-BelObservationDay.ps1` wrapper. Readback confirms **Ready**, one trigger, no repetition, December 30 08:55 IST, interactive user, eight-hour execution limit, futures/options and V3 prospective observation selected. Expected automatic shutdown after the stock-derivative close at 15:47 IST (cash 15:30, derivatives 15:45, two-minute grace). No recurring tasks were created. User must keep the device awake, signed in and on mains power; the task does not wake the computer or start late, and battery start/continuation is disabled. The one-shot task does not run the data collectors until the launcher rechecks the actual date, clock, credentials, local storage, SQL and configuration.

The wrapper records every 30-second health checkpoint, including feed/depth/flow/liquidity/derivatives coverage and queue state, in `%LOCALAPPDATA%\NiftySystem\reports\BEL-Research-2026-12-30.jsonl`. The API writes the daily report and drains its archive at shutdown, then the existing V2 and V3 post-close evaluators run. `src/bel_v2/phase6b_report.py` was added as a narrowly scoped one-day report finalizer, invoked by `-Phase6BReport` even when the wrapper reports a recoverable execution failure. It reads persisted evidence, checks prior candle content and protected artifacts, and appends the actual results to this report and updates the Phase 6B tracker row. Its no-session rehearsal ran against actual read-only SQL with isolated report paths: 498,296 prior records unchanged, zero duplicate groups, protected hashes matched, prospective day not counted. It does not request provider data or invoke inference or trading. There is no continuous Codex polling.

The preserved five plans, cutoffs, hashes and CAL01 qualification gates are those in [Phase 5D](BEL_V3_Phase05D_Calibration.md). V3 decisions remain NO_TRADE. The day is eligible toward 30+ prospective sessions only after successful, complete, checksum-valid archived capture, independently matured outcomes, frozen identity verification and integrity checks. No trading or accuracy claims from a scheduled run. Option IV/Greeks remain unavailable unless genuinely supported; the existing approved profile keeps Greek polling disabled.

## Current state before the session

Actual provider preflight authentication/profile reads completed. **Live observation has not started**. At registration there were no collected session packets, predictions, outcomes or prospective sessions to report. Data collection and model qualification remain pending. The automatic post-session section is populated after the approved one-shot attempt finishes, including failure/partial evidence where applicable.

To inspect the one-shot task before the session:

```powershell
Get-ScheduledTaskInfo -TaskName 'BEL-Research-2026-12-30'
w32tm /query /status
```

To revoke the pending run before start, the operator can disable the one-shot task. If a power outage or missed startup prevents the wrapper from reporting, the existing task's result and persistent logs must be reviewed before claiming a session completed. No automatic restart on a different date is authorized. Phase 6B remains in progress until the actual session and its independent close review finish.

## December 30 startup recovery

The original one-shot task ran at 08:55 IST and ended with exit code 1. Its persistent checkpoint log records STARTING at 08:55:03 and REVIEW_REQUIRED at 08:55:38, with no health samples. The failure report generated at 08:58:31 found zero live archive manifests and no new market candles. Windows Task Scheduler's Operational event log is disabled, so the original exception text is unavailable. At 09:10:57 the clock still reported Leap Indicator 3 and the normal resync returned access denied (0x80070005), consistent with the launcher's existing clock-gate failure.

An elevated Windows Time resync was requested through the Windows UAC mechanism. At 09:11:30 IST the actual status changed to Leap Indicator 0, stratum 5, with a new successful sync timestamp. The existing startup clock requirement remains intact. No service or provider collector was started before that verification.

At 09:12:08 IST, approximately 2.85 minutes before the regular cash market open, the existing one-day wrapper was launched once under the user-authorized December 30 profile (recovery process 21048). Prior to launch no service listener, owned launcher state or same-day BEL archive existed. This is a delayed application startup, not yet evidence of missed regular-session data. The persisted `RECOVERY_REQUESTED` and subsequent `STARTING` checkpoints distinguish this recovery from the failed task. Actual first valid tick, first eligible completed candle and missing-session coverage are determined from the run and independent post-close report. No second scheduled task or duplicate collector was created. Cash/derivative session boundaries, model hashes, thresholds and NO_TRADE restrictions remain unchanged.

Recovery launcher output and errors are preserved in `%LOCALAPPDATA%\NiftySystem\reports\BEL-Research-2026-12-30-recovery.out.log` and `BEL-Research-2026-12-30-recovery.err.log`. The wrapper retains the existing automatic stop and Phase 6B finalizer.

**Recovered runtime evidence (09:14–09:17 IST):** the local preflight passed (SQL verified, six migrations, credentials/TOTP configuration present). The Release build passed with zero warnings/errors. All six owned services (8000, 8188, 8190, 8193, 5193 and 4200) reported healthy before 09:15; the first health checkpoint was recorded at 09:14:13 IST. Angular HTTP returned 200, SQL and all Python health checks passed, and the V3 worker was enabled with NO_TRADE. At 09:15:24 NIFTY had a valid tick; BEL was still authenticating. By 09:15:35 both collectors were connected; the provider session was obtained, depth snapshots and futures/options packets were arriving. At 09:17:01 depth and liquidity reported RECEIVING (40 accepted depth snapshots); OFI was still unavailable. The system was DEGRADED because full opening coverage/feature quality had not been established. At 09:16:35 futures 238 packets, options 271 and OI 509 were recorded; V3 archived five unavailable scores, zero worker/feature/archive drops and zero prediction failures. These are initial observed counters, not final daily totals.

Read-only SQL verification of the opening 09:15–09:16 IST one-minute slot returned one finalized row per symbol: BEL, 22 observed ticks, `Sparse` (quality 1); NIFTY, 39 observed ticks, `Observed` (quality 2). The coverage monitor showed BEL 0/1 eligible, NIFTY 1/1 at 09:16:35. BEL's opening slot is therefore initially ineligible for validated prediction input even though a row exists. No record was modified to conceal the gap. The independent close report must reconcile every actual slot and cannot claim a complete prospective day from the delayed run alone. Recovery process remains in progress, with the original automatic 15:47 IST shutdown and post-close reporting. No recurring or replacement scheduled task, model change, or broker order was performed.

## Automatic post-session verification
Generated 2026-12-30T15:51:32.241564+05:30 for 2026-12-30.
**LIVE_VALIDATION_PENDING (partial or failed integrity) | RESEARCH_ONLY | NO_TRADE | MODEL_QUALIFICATION_PENDING**

Wrapper checkpoints: STARTING, REVIEW_REQUIRED, RECOVERY_REQUESTED, SAMPLE.
Health samples: 781. Daily report: BEL-20261230-20261230T101701642Z-42ec4d45222248b7af0484a4b1462ecd.json.
Counted toward prospective validation: **No**.

### Collector and archive evidence

Peak sampled CPU: 5.6054%. Peak sampled process memory bytes: 1435078656.
Archive partition bytes: 925,551,393. Archive manifests: 19.
- Nifty: final connection STOPPED, last valid tick 2026-12-30T09:59:59+00:00, reconnects 2, drops 0; fresh samples after reconnect 307.
- Bel: final connection DISCONNECTED, last valid tick 2026-12-30T09:57:28+00:00, reconnects 1, drops 0; fresh samples after reconnect 0.
- Depth accepted snapshots: 10972. Futures packets: 27374, options: 20807, OI: 48181, IV: 0.
- Receiving/fresh health samples (of 781): depth 405, OFI 0, liquidity 405, futures 568, options 0.
- V3 archived 1850, unavailable 1850, SignalR sent 1850, queue drops 0, pending 0.

| Archive dataset | Rows | Bytes | Completion | Drops / gaps / invalid |
|---|---:|---:|---|---|
| bel_v2_decisions | 4070 | 3414371 | COMPLETED | 0 / 0 / 0 |
| bel_v2_features | 370 | 3226020 | COMPLETED | 0 / 0 / 0 |
| bel_v3_decisions | 1850 | 6679118 | COMPLETED | 0 / 0 / 0 |
| breakout_trap_features | 370 | 2867424 | COMPLETED | 0 / 0 / 0 |
| derivatives_diagnostics | 119454 | 18821981 | COMPLETED | 0 / 0 / 0 |
| diagnostics | 18151 | 10587176 | INCOMPLETE | 0 / 10972 / 7089 |
| events | 0 | 0 | INCOMPLETE | 0 / 10972 / 7089 |
| futures_features | 58944 | 141762637 | COMPLETED | 0 / 0 / 0 |
| futures_quotes | 27374 | 27458054 | COMPLETED | 0 / 0 / 0 |
| liquidity | 0 | 0 | INCOMPLETE | 0 / 10972 / 7089 |
| market_depth | 10972 | 22878326 | INCOMPLETE | 0 / 10972 / 7089 |
| market_regime_features | 370 | 90751171 | COMPLETED | 0 / 0 / 0 |
| option_quotes | 20807 | 23700917 | COMPLETED | 0 / 0 / 0 |
| options_features | 52164 | 526965514 | COMPLETED | 0 / 0 / 0 |
| order_book | 10972 | 20315914 | INCOMPLETE | 0 / 10972 / 7089 |
| order_flow | 0 | 0 | INCOMPLETE | 0 / 10972 / 7089 |
| recovery_features | 370 | 4749099 | COMPLETED | 0 / 0 / 0 |
| sudden_movement_diagnostics | 370 | 2836417 | COMPLETED | 0 / 0 / 0 |
| sudden_movement_features | 370 | 5026291 | COMPLETED | 0 / 0 / 0 |

V3 observed publication latency from minute close: median 2.984s, p95 3.044s across 1850 decisions.
Clock/hash-valid research estimates recorded: 0; diagnostic calls: 0. All accepted records must remain NO_TRADE.

### SQL and candle coverage

Candle total 499,329; pre-session rows 498,296; protected prior candle hash unchanged: True; duplicate timestamp groups: 0; migrations unchanged: True.

| Symbol | Minutes | Quality (enum) | Count | First UTC | Last UTC | Observed ticks | Null volume | Invalid/incomplete |
|---|---:|---:|---:|---|---|---:|---:|---:|
| BANKNIFTY | 5 | 3 | 74 | 2026-12-30T03:45:00Z | 2026-12-30T09:50:00Z | 21753 | 74 | 0 |
| BEL | 1 | 1 | 4 | 2026-12-30T03:45:00Z | 2026-12-30T09:56:00Z | 34 | 4 | 0 |
| BEL | 1 | 2 | 366 | 2026-12-30T03:46:00Z | 2026-12-30T09:57:00Z | 10931 | 0 | 0 |
| BEL | 5 | 1 | 2 | 2026-12-30T03:45:00Z | 2026-12-30T08:20:00Z | 131 | 2 | 0 |
| BEL | 5 | 3 | 70 | 2026-12-30T03:50:00Z | 2026-12-30T09:50:00Z | 10679 | 0 | 0 |
| NIFTY | 1 | 2 | 375 | 2026-12-30T03:45:00Z | 2026-12-30T09:59:00Z | 22424 | 375 | 0 |
| NIFTY | 5 | 3 | 75 | 2026-12-30T03:45:00Z | 2026-12-30T09:55:00Z | 22424 | 75 | 0 |
| PSE | 5 | 1 | 1 | 2026-12-30T08:40:00Z | 2026-12-30T08:40:00Z | 179 | 1 | 0 |
| PSE | 5 | 3 | 66 | 2026-12-30T03:45:00Z | 2026-12-30T09:35:00Z | 19436 | 66 | 0 |

| Symbol | Minutes | Expected | Valid | Missing |
|---|---:|---:|---:|---:|
| BEL | 1 | 375 | 366 | 9 |
| BEL | 5 | 75 | 70 | 5 |
| NIFTY | 1 | 375 | 375 | 0 |
| NIFTY | 5 | 75 | 75 | 0 |
| BANKNIFTY | 5 | 75 | 74 | 1 |
| PSE | 5 | 75 | 66 | 9 |
| DEFENCE | 5 | 75 | 0 | 75 |

### Independent V3 outcome evaluation

Complete day: False. Eligible minutes: 0; decision records: 1850/1850; matured evaluated rows: 0.
No complete prospective aggregate is available for this date. Partial records are retained without qualification.

### Integrity and final status

Protected model and dataset trees unchanged: True.
Prospective day accepted: False. No model promotion or threshold change. At least 30 genuine eligible sessions and CAL01 support remain required.

## December 30 post-close defect correction and retrospective verification

**OFFLINE_VERIFIED for the corrected software paths | LIVE_VALIDATION_PENDING | MODEL_QUALIFICATION_PENDING | RESEARCH_ONLY | NO_TRADE.** The original `REVIEW_REQUIRED` checkpoint and incomplete December 30 outcomes remain intact. The failed 16:00 automation lacked local Windows access; corrections were executed in the local worktrees after independently confirming the API, collectors and all six application listeners stopped and the archive writer had drained. No authenticated provider calls or database changes were made during correction.

### Immutable evidence and data quality

The final daily JSON recorded 316,006 accepted/queued/written envelopes, zero pending, failed or dropped. The independently verified 19 manifests contain 19,803 Parquet files and 326,978 physical rows (envelopes fan out). All file sizes, SHA-256 digests and row totals matched before and after replay; zero orphan/partial files. Physical Parquet bytes were 912,040,430. Thirteen manifests are COMPLETED and six remain INCOMPLETE (depth, book, flow, liquidity, events, diagnostics). Original manifest gaps, invalid counts and recorded missing ranges have been retained.

| BEL minute IST | Actual SQL evidence | Accepted archived depth snapshots | Assessment |
|---|---|---:|---|
| 09:15 | Sparse, 22 ticks, NULL volume | 22 | First subscription after open, no authoritative cumulative CTS baseline |
| 13:49 | Absent | 0 | No accepted depth or stored minute; original raw rejected/quote packets absent |
| 13:50 | Sparse, 8 ticks, NULL volume | 8 | Following missing minute, interval volume cannot be established |
| 15:12 | Absent | 0 | No accepted depth or stored minute |
| 15:13 | Sparse, 1 tick, NULL volume | 1 | Following missing minute, insufficient price/volume evidence |
| 15:25 | Absent | 0 | No accepted depth or stored minute |
| 15:26 | Sparse, 3 ticks, NULL volume | 3 | Following missing minute, volume unknown |
| 15:28 | Absent | 0 | No accepted depth or stored minute |
| 15:29 | Absent | 0 | No accepted depth or stored minute |

BEL 1m 366/375 valid; 5m 70/75 (ineligible starts 09:15, 13:45, 13:50, 15:10, 15:25). NIFTY 375/375 minutes and 75/75 five-minute bars; BANKNIFTY 74/75 (15:25 gap); PSE 66/75 (14:10, 14:15, 14:40, 14:45, 14:50, 15:10, 15:15, 15:20, 15:25); DEFENCE 0/75. The only sampled reconnect increment occurred at 15:30:43; no queue drops. Original index master/subscription details and rejected raw packets were not persisted, so precise causes of index and depth rejections cannot be retrospectively proven. DEFENCE is optional in the existing resolver; PSE fallback and missing-feature guards remain. New subscriptions log resolved public symbol names. The index quote decoder now ignores unavailable provider index sequence numbers and accepts changed prices at the same exchange timestamp, with duplicate/out-of-order timestamp protections. No causal assertion that this explains every missing historical slot.

The BEL collector connects during the verified pre-open buffer, retains only a genuine measured pre-open cumulative baseline, archives accepted quote observations and their volume availability, and does not treat cumulative day volume as continuous-session traded volume. Without an actual baseline, NULL and Sparse remain required. The read-only gap planner enumerates effective-dated windows and distinguishes existing ineligible rows from absent slots. No reconciliation request or SQL update was authorized; the session-prefix feature guard correctly refuses the incomplete history. The retrospective SQL export retains original quality, timestamps and volume rather than promoting rows to HistoricalValidated. It generated 375 rows with `GAP_OR_INVALID_SESSION_PREFIX` and passed three truncated-prefix comparisons. No frozen feature semantics were relaxed.

### Market depth, derivatives and CAS

SmartAPI does not document contiguous sequence numbers for each subscribed instrument. Forward increments no longer imply packet loss in the parser, OFI, liquidity, archive segmentation or replay reader. Explicit disconnect, queue loss, timestamp gaps, partial/invalid books, duplicate and backward sequence protections remain. Categorized rejected-packet diagnostics retain the last valid snapshot only within its original freshness deadline; the OFI/liquidity baseline is invalidated for unusable observations. Old raw invalid packets are unavailable, so the 7,089 historical failures cannot be assigned an invented cause. New diagnostic reasons distinguish identity, length, clocks, trade fields, level side/order, crossed books and sequence ordering.

| Measurement | Original live | Corrected retrospective |
|---|---:|---:|
| Accepted depth snapshots | 10,972 | 10,972 |
| OFI comparisons | 0 | 7,029 |
| OFI resets | 10,972 | 3,942 |
| Liquidity events | 0 | 43 |
| Liquidity transitions | 0 | 133 |
| Liquidity discontinuities | 10,972 | 3,942 |

The retrospective tool used original depth and diagnostics, ignored unsupported sequence-jump markers and retained genuine time gaps and rejection/disconnect boundaries. It verified source part hashes and executed the corrected production calculators; no new archive or prospective records were written. These events are retrospective research only. All 48,181 previously accepted NFO quote payloads (two futures and 22 option contracts, 48,181 actual OI observations, zero IV) also replayed through the corrected DerivativeTape with zero replay rejections. The wider 58,964 accepted counter includes cash spot observations. The original 60,490 rejected derivative diagnostics classify 53,735 INVALID, 5,749 STALE, 754 OUT_OF_ORDER, 228 MASTER_UNAVAILABLE and 24 MARKET_CLOSED; exact invalid-packet data was not retained. New sanitized rejection identity/clock/sequence details and categorized counts, read-time contract freshness, monitored versus full-chain/PCR coverage and `SpotFresh` retain partial valid observations without claiming a complete chain. Greeks stay disabled.

Cash CTS ends 15:30 IST. CAS transition 15:30–15:31 and auction 15:31–15:40 are separately archived as raw observation fields when available; unknown indicative or match semantics remain unverified. No CAS packet enters CTS aggregation, VWAP, ATR, relative volume or ML inputs. Stock NFO parsing and subscriptions use their separate 15:45 close. The archived BEL depth ends 15:27:28, final eligible one-minute candle closes ₹399.25 at 15:28, final eligible five-minute candle closes ₹399.00 at 15:25; no post-15:30 BEL candle was persisted. Original auction packets were discarded by the old implementation, so no December 30 auction values can be reconstructed. Public NSE [daily bhavcopy](https://nsearchives.nseindia.com/content/cm/BhavCopy_NSE_CM_0_0_0_20261230_F_0000.csv.zip) returned HTTP 404 at both post-close checks; official closing-price reconciliation remains pending. No synthetic price/volume or historical correction was made. [NSE CAS 2.0 schedule](https://betanseapi.nseindia.com/static/products-services/closing-auction-session).

### Inference, APIs, Angular and reporting

Both live release workers were enabled on December 30, but V2 4,070/4,070 and V3 1,850/1,850 decisions were unavailable. All 375 quality-preserving retrospective BEL feature rows were unavailable and all 1,875 V3 plan evaluations returned `INVALID_FEATURES_OR_CLOCK` following the prefix failure. The actual five-model smoke tests on trusted eligible R02 research fixtures matched saved probabilities. V3 plan hashes, calibrator/threshold identities and ordering remain pinned: sudden fall 5m sigmoid 0.10, volatility expansion 5m raw 0.40, base formation 3m sigmoid 0.70, percent bull trap 3m raw 0.30, failed recovery 5m sigmoid 0.20. No qualification or threshold change. Separate NIFTY V1 retrospective inference at 14:00 IST used 57 actual completed five-minute SQL bars and produced DOWN 0.2863138373, SIDEWAYS 0.2982313960, UP 0.4154547667 with original internal zero-volume convention and preserved SQL NULL. This does not count as a new prospective observation.

The legacy V2 panel matched the user's CAT-Cr-plain/temperature, 6,920 rows, 52 events (`FALL_excursion_pct_5:1`, R01, WF01R/CAL01 release `4abae9b5fb33cbe5de31e5288691bfd9f3c425c522deda11009dc266e192de2e`). V3 review separately displays R02, SEL-R02-01 release `cfb4d4a60e9d4ffb346a3c62f4c1fc906003fc10eff40538b1d367e18b43d59a`, five pinned plans, selection/calibration/historical metrics and independent prospective review. Added read-only `GET /api/bel/v3/review` and `/api/bel/v3/observation/latest`; actual Angular proxy review returned HTTP 200 with all five plans after the `/api/bel/v3/**` proxy correction. Latest observation endpoint is empty when observation disabled. Angular subscribes to `BelV3ResearchDecision` with release, identity, availability, probability and NO_TRADE checks; stale live records cannot enter historical/replay display. Depth OBI/spread use order-book API imbalance and OFI/liquidity read their own APIs, with stale and unavailable values withheld. Option inventory displays per-contract stale/fresh status. The actual headless Chrome smoke rendered `/bel-intelligence`, both release choices, RESEARCH_ONLY, NO_TRADE and expected unavailable state. Windows interactive browser control was unavailable; detailed review API data and Angular unit integration checks passed; no claim of corrected live SignalR delivery.

V2 evaluator's `window(day)` name collision with recovery `window(rows,i,h)` corrected using effective-dated `session_window`; both actual post-close evaluators reran successfully. Original wrapper remains REVIEW_REQUIRED. Both review.json files have zero included sessions, December 30 incomplete and no prospective metrics. The report finalizer log has `counted=False protected=True`. No retrospective results were added to prospective qualification.

### Storage, test and integrity results

Corrected storage projection uses measured per-dataset Parquet bytes, actual elapsed capture duration and calendar session length. At verification: 912,040,430 daily Parquet bytes, ~0.908 GB projected per trading session, ~27.25 GB for 30 sessions, ~222.0 GB free, ~238.5 sessions after reserve. Earlier reported 1.16 days / ~5.62 TB was caused by multiplying whole-archive bytes per depth snapshot by an assumed packet rate.

| Verification | Result |
|---|---|
| .NET Release solution build | PASS, 0 warnings / 0 errors |
| .NET full regression | PASS, 334 passed / 5 skipped; final targeted regression 7 passed (additional index test included) |
| Python full regression | PASS, 533 passed / 9 skipped, 163 subtests; Starlette TestClient deprecation warning |
| Angular regression / production build | PASS, 43 passed; production build succeeded |
| SQL and offline service integration | PASS, six services healthy in Historical profile, then stopped |
| Protected data and models | PASS, both entire tree hashes match pre-session baseline |
| SQL integrity | PASS, 499,329 candles, prior 498,296 hash unchanged, 0 duplicate groups, 6 migrations unchanged; PredictionHistory 37 and BelPaperSignals 0 unchanged during correction |
| Original prospective archive | PASS file integrity, six manifests INCOMPLETE; 0 mismatched/orphan files |
| Live BEL V3 prediction / official close | LIVE_VALIDATION_PENDING; 0 eligible feature rows, official bhavcopy not available |

Changed .NET files: `SmartApiMarketDepthParser`, `BelMarketDepthService`, `BelOrderFlowService`, `BelLiquidityDetectionService`, `MarketDepth`, `BelMarketDataArchiveService`, `ParquetArchiveBackgroundWorker`, `ParquetFiles`, `ArchiveReplay`, domain `Archive` and `BelDerivatives`, `BelLiveCollector`, `BelGapRecovery`, `DerivativeTape`/`Derivatives`, `BelDerivativesService`, `BelOptionsChainService`, `BelV2FeatureService`, `BelV3ResearchService`, `BelV3DecisionWorker`, `BelDerivativesController`, `ObservationMonitor`, `Program`, `tools/BelArchiveReplay/Program.cs`, `tools/BelFeatureReplay/Program.cs` and targeted test files `BelDepthTests`, `BelTests`, `BelOrderFlowTests`, `BelLiquidityTests`, `BelArchiveTests`. Python: `src/bel_v2/archive_reader.py`, `prospective.py`, `calibration/prospective_api.py`, `tests/test_bel_v3_observation.py`. Angular: `bel-intelligence.component.{ts,html}`, `bel-intelligence.ts`, `bel-evidence.component.ts`, `market-feed.service.ts`, `bel-intelligence.spec.ts`, `proxy.conf.json`. No model, dataset, feature order, thresholds, migration or stored candle edits.

### December 31 one-shot readiness

Offline correction gates, regression, retrospective checks, model integrity, read-only SQL and service integration passed. Genuine missing observations and provider rejection details remain research limitations; availability gates will abstain as needed. Clock Leap Indicator 0, stratum 5, last successful sync December 30 at 13:44:50 IST; archive write/delete-on-close probe passed and disk capacity was adequate. The approved NSE/NFO/private archival scope remains the same as December 30. Binding-only live configuration verification passed with 30 reserved slots and no host/provider session started; NSE effective-dated PlanOnly confirmed December 31 regular CAS2 day. Existing startup will recheck actual date, clock, SQL, credentials, archive permissions and service ownership before starting the approved observation. Next-day full runtime preflight is inherently date-gated. No current live collection, recurring registration or duplicate task.

Registered one Windows scheduled task `BEL-Research-2026-12-31` with one trigger, 08:55 IST, no repetition, eight-hour execution limit and no late-start setting. Expected automatic shutdown 15:47 IST after BEL stock derivatives close. Registration readback confirmed V3, futures and options flags. Keep device awake, signed in and connected to mains power. Original December 30 REVIEW_REQUIRED and all model qualification restrictions are preserved. This is software readiness for supervised research only; no broker orders or model activation.

```powershell
Get-ScheduledTaskInfo -TaskName 'BEL-Research-2026-12-31'
.\Check-NiftySystem.ps1
```
