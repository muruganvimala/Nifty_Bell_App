# BEL V3 Phase 6A — Prospective observation readiness

2026-12-29 | **OFFLINE_VERIFIED | LIVE_VALIDATION_PENDING | DATA_COLLECTION_REQUIRED | MODEL_QUALIFICATION_PENDING | NO_TRADE**

## Research observation integration

The existing loopback Python research service (port 8193) now exposes `GET /v3/model-status` and `POST /v3/predict-batch` alongside CAL01. The separate .NET `BelV3ResearchService` pins the five `SEL-R02-01` plans, model SHA-256, feature-order hash, calibrator hash, threshold hash, method and horizon. The Python loader checks all 47 release manifest entries and each frozen model file against its pinned hash. V1/V2 routes and model selection remain intact.

| Research plan | Method | Frozen diagnostic cut |
|---|---|---:|
| Base formation 3m | Sigmoid | .70 |
| ATR volatility expansion 5m | Raw | .40 |
| Sudden fall 5m | Sigmoid | .10 |
| Failed recovery 5m | Sigmoid | .20 |
| Bull trap 3m | Raw | .30 |

These five cuts remain unqualified. The batch receives the existing full BEL-FEATURES-1 row, checks the R02 C population's required values and clocks, and selects only the exact frozen per-plan ordered inputs. No advanced observation is inserted into these models. Conditional recovery/base and percent trap cohorts are evaluated causally; trap purging covers both directions before considering any outcome. Unknown schema, clock, invalid inputs or stale response return `UNAVAILABLE`, while all accepted estimates remain `RESEARCH_ONLY`, `qualified=false`, `NO_TRADE`. Source `SQL_CLOSE_PROXY` is allowed only for explicit research replay; prospective capture requires `LIVE_OBSERVATION` and an actual post-freeze session. NumPy diagnostic booleans and timestamps were converted to JSON-native booleans and ISO-8601 strings during HTTP integration testing. Probability calculations and frozen parameters are unchanged.

`BelV3DecisionWorker` subscribes to the existing finalized-minute feature publisher via its own bounded queue. It uses one local batch request per minute, preserving the independent V2 worker, and never runs on the WebSocket receive path. It archives all five outcomes including unavailable/abstained scores in `bel_v3_decisions` (`BEL-V3-CAL-1`) using the existing Parquet envelope; feature input values and source clocks are retained in the existing feature archive. Each record supplies a deterministic identity from symbol, target, model/calibrator/threshold hashes and original observation time, feature availability/decision/calculation timestamps, recorded score availability, data quality, cohort, raw/calibrated probability, threshold result and abstention reason. `BelV3ResearchDecision` is a separate SignalR event to the BEL group. No Angular changes were required for research capture. V3 is enabled only by the separate `Observation:V3Prospective` launcher flag, with approved V2 prospective capture, archive and depth; otherwise both V3 observation and publication are disabled.

The worker suppresses duplicate/out-of-order timestamps in a running session and drains its queue before the archive writer stops. Same-date previous V3 archive detection fails closed with `ReviewRequired`; a restarted process never creates another ambiguous decision archive. Reconnection within one process uses existing collector sequence/gap protection. Cross-process same-day recovery needs operator reconciliation; this is a documented availability limitation rather than a claim of uninterrupted capture. `/api/bel/v3/observation/status` exposes V3 queue, drops, archive count, unavailable count, SignalR count and release. Existing system status and daily report expose `ResearchV3`, with sidecar hash health checked when selected.

## Independent outcome journal and prospective protocol

`src/bel_v2/prospective_v3.py` reads the checksum-verified feature and V3 Parquet archives only after the approved session has closed. It checks unique signal/target/time identities, release/model/calibrator/threshold hashes, score and feature-clock linkage, original C eligibility and conditional cohort. The evaluator uses the existing R02 movement, recovery and trap outcome formulas with complete contiguous future minute windows and no horizon bridging of gaps or sessions. Causal trap purge is repeated independently. Invalid, incomplete and unavailable observations are retained explicitly. Reliable matured targets are recorded independently with original signal IDs, actual score availability, maturity time, actual outcome, target group, calibration scores, future-touch lead and directional-onset lead when defined. Outcome data cannot call inference or refit any classifier. Atomic date JSON and review JSON are stored under `reports/SEL-R02-01-prospective`; repeated evaluation of identical archived inputs is idempotent, and changed outcomes for an already recorded date are rejected. Duplicate or ambiguous archive sessions fail closed. Complete coherent days enter the aggregate; incomplete observed days are listed separately. Regime and available advanced-source strata remain descriptive.

The [Phase 5D protocol](BEL_V3_Phase05D_Calibration.md) governs the prospective sample. Freeze `SEL-R02-01` manifest `cfb4d4a60e9d4ffb346a3c62f4c1fc906003fc10eff40538b1d367e18b43d59a` and plans digest `f1852ae045ae00efc169a15f92cf472ce023ddeeb71ea5f4d261851c45b160e6`, unchanged thresholds and CAL01 horizon cooldown. At least 30 complete genuinely unseen regular sessions must be recorded after December 29. All declared gates remain required: minimum 15 eligible sessions per evaluated target, 10 active signal sessions, 50 alerts, 30 true distinct events, 20 hits, 20% minute and event recall, 1% coverage, <=1 false alert/session and both session-block precision lower bounds at the claimed 70%, 80% or 90% level. Collect more sessions if event counts are inadequate. No retuning or promotion using this prospective evaluation sample. The evaluator reports raw/calibrated reliability, precision, event recall, coverage/abstentions, false alarms/session, lead time and 1,000-replicate session intervals; all review decisions remain `MODEL_QUALIFICATION_PENDING` and `NO_TRADE`.

## Advanced data readiness and offline operations

| Capability | Actual offline evidence | Live status |
|---|---|---|
| Five-level depth and OBI | Existing decoder, actual best-five prices/quantities, weighted imbalance and missing-level tests | Provider/account validation pending |
| OFI and liquidity | Existing normalization, elapsed-time windows, gaps/reconnect resets, replenishment/absorption, bounded queues | Genuine observations pending |
| BEL futures basis/OI/positioning | Existing derivative resolution, expiry, basis, OI and quality tests | Entitlement and coverage pending |
| Options PCR, IV and Greeks | Existing chain/PCR and null/quality tests; IV only on genuine observations | Greek polling remains disabled in the approved launch profile; IV/Greeks availability unverified |
| Archive, worker, SignalR | V3 five-packet synthetic Parquet round trip in .NET and Python, duplicate suppression, graceful drain, mocked reconnect and gap cases | Actual packet delivery, drop rates and live coverage pending |
| Unattended operation | Existing dated wrapper extended with `-V3Prospective`, launcher and monitoring, daily post-close V3 evaluator, PowerShell syntax and binding-only verification | No scheduled task registration or live startup performed |

No advanced values are synthesized. Existing subscription planning reserves at most 30 token/mode slots with depth, futures and options selected. That is a planning bound and not evidence of account entitlement or active quota. The final archive check found `D:\MarketDataArchive` **absent**, with 207.86 GiB free on D. The operator must approve archive and SQL/report retention, provision the directory and ACL, verify current provider entitlements/static IP, account-wide socket capacity, exchange regular session and clock synchronization. The existing live preflight performs local checks after authorization; no writable ACL or actual provider availability has been inferred. The approved date must be present in the verified calendar. Read-only SQL target and data integrity were verified; no authenticated preflight or simulated live login was attempted.

## Verification

- .NET Release solution build succeeded, 0 warnings and 0 errors. Targeted .NET run **57 passed, 1 skipped**, covering V3 binding, score-hash/clock guard, batch JSON contract, no promotion, duplicate/SignalR/Parquet, existing archive recovery and depth/OFI/liquidity/derivative/calendar cases. The isolated SQL-writing paper rehearsal was intentionally skipped because this phase prohibits database writes.
- Targeted Python **29 passed, 1 skipped**, including five actual frozen replay results, invalid/cohort/freeze/clock guards, complete-window outcomes, duplicate/incomplete outcome handling, V2 prospective/calibration regression and Python readback of the .NET V3 synthetic Parquet fixture. The optional old CAL01 archive fixture was absent. Installed TestClient emits a Starlette deprecation warning. No Angular source changes or frontend dependency changes; no Angular build was required.
- Actual loopback server at 8193 started for offline research only and then stopped. V2 `model-status` HTTP 200 (71 plans), V3 `v3/model-status` HTTP 200 (5 plans). Every V3 batch replay matched the actual saved frozen raw and calibrated probabilities to 1e-12. Returned calibrated examples: base .9035612607, expansion .4052544613, fall .0104042779, failed recovery .1106009618, bull trap .1070960434; all HTTP 200, `NO_TRADE`. Replay uses R02 historical features, never market-live observations. See `BEL_V3_Phase06A_Http.log`.
- `Start-NiftySystem.ps1 -Mode LiveObservation -VerifyBindingOnly -Depth -Futures -Options -ArchiveApproved -Prospective -V3Prospective` succeeded. CAL01 71 plans/138 pinned model files, V3 5 plans, binding and 30-slot bound checked with **no .NET host started**. `Invoke-BelObservationDay.ps1 -RegularSession '2026-12-30' -V3Prospective -PlanOnly` produced 08:55 IST startup / 15:32 IST shutdown, archive absent. No scheduled task was registered; the task lookup found no matching task. Actual market-day reconnect, archive permissions, collector health, delivery latency and unattended shutdown still need authorized validation.
- Before/after SQL counts unchanged: 498,296 MarketCandles, 6 collection statuses, 1 live collector status, 12 predictions, 0 paper signals and 6 migrations. Full ordered candle digest `6c18932c7d66aaf1f1efc9ef00b1db21b10992d376c7185626ad0bba15609d59`. Data tree 955 files digest `d35a2a55ac2c0dceb2ae1c3eb986ef8730053d8c43c9594395092c2a81bcdc9e`; models tree 11,555 files including SEL release digest `83b41daab9445cdaf128c7d470768474d135377ff1b419a9eb822a4126cda895`. Both identical. R02 and V3 phase release manifests verified. No model refitting or new model artifacts.

## Commands for a separately approved session

This template uses December 30, 2026 only as the verified plan-preview example; it does not authorize the session. Provision the explicitly approved archive and verify entitlements before proceeding. From the .NET root:

```powershell
Set-Location D:\Project\nifty\nifty
$day = '2026-12-30' # replace with the actual approved post-freeze regular session
.\Invoke-BelObservationDay.ps1 -RegularSession $day -V3Prospective -PlanOnly
```

**Supervised:** after approval and archive provisioning, use the existing day wrapper between 08:55 and before 09:15 IST. It starts the existing launcher and logs health; V2 and V3 evaluators run post-close. Add `Futures` and `Options` individually only if those entitlements and retention are approved. No orders can be authorized by the V3 plans.

```powershell
$approved = @{RegularSession=$day; EntitlementsConfirmed=$true; ArchiveApproved=$true; PersistenceApproved=$true; V3Prospective=$true}
# $approved.Futures=$true
# $approved.Options=$true
.\Invoke-BelObservationDay.ps1 @approved
```

On an approved date the operator can alternatively run a direct preflight and launcher, with the same flags rather than two concurrent start paths:

```powershell
$run = @{Mode='LiveObservation'; RegularSession=$day; PersistenceApproved=$true; Depth=$true; ArchiveApproved=$true; Prospective=$true; V3Prospective=$true; StopAllAtClose=$true}
.\Start-NiftySystem.ps1 @run -PreflightOnly
.\Start-NiftySystem.ps1 @run -OpenDashboard
```

For direct launch, run the independent V3 evaluator after verified close and orderly shutdown (the dated wrapper already does this):

```powershell
Set-Location D:\Personal\Project_tut\NiftyLightGBM_App
.\.venv\Scripts\python.exe -B -m src.bel_v2.prospective_v3 --archive D:\MarketDataArchive --reports "$env:LOCALAPPDATA\NiftySystem\reports" --day $day
```

**Unattended** after separate explicit approval for each future date, under the same account and awake machine. This registration command has not been executed in Phase 6A:

```powershell
Set-Location D:\Project\nifty\nifty
.\Invoke-BelObservationDay.ps1 @approved -Schedule
Get-ScheduledTaskInfo -TaskName "BEL-Research-$day"
```

Health and research checks during an authorized run:

```powershell
.\Check-NiftySystem.ps1
Invoke-RestMethod 'http://127.0.0.1:5193/api/bel/v3/observation/status'
Invoke-RestMethod 'http://127.0.0.1:5193/api/bel/v2/system/status'
Invoke-RestMethod 'http://127.0.0.1:8193/v3/model-status'
# After close:
Get-Content "$env:LOCALAPPDATA\NiftySystem\reports\SEL-R02-01-prospective\review.json" -Raw
```

Use `.\Stop-NiftySystem.ps1` only for the owned run when an operator must stop. The dated wrapper performs automatic stop, archive drain, manifest verification, daily integrity checks and post-close evaluation without Codex monitoring. Inspect health/review logs before counting an observed day. Incomplete sessions, stale predictions and unavailable sources remain explicit; date registration is always separately authorized.

## Change inventory and remaining blockers

Created `backend/NiftyPrediction.Application/BelV3ResearchService.cs`, `nifty/Hubs/BelV3DecisionWorker.cs`, `backend/NiftyPrediction.Tests/BelV3ObservationTests.cs`; Python `src/bel_v2/calibration/prospective_api.py`, `src/bel_v2/prospective_v3.py`, `tests/test_bel_v3_observation.py`. Extended feature publisher, profile, health monitor, program registration, Parquet version mapping, Python archive reader and research route/inference serialization. Launcher, common health check, Check-NiftySystem and dated wrapper now support the separate V3 flag. No SQL schema or deployment configuration change; no production model activation, authenticated provider connection, scheduled task registration or broker order. Existing V1/V2 services and NO_TRADE remain protected.

**Phase 6A complete offline.** Remaining blockers are operator archive provisioning/approval, account permissions and actual supervised regular-session validation; at least 30 genuinely unseen complete sessions with adequate distinct events are still required. The system has no qualified trading model. Await explicit live observation approval; Phase 6B has not started.
