# Phase 6A · Operator runbook

**OFFLINE_VERIFIED · LIVE_VALIDATION_PENDING · DATA_COLLECTION_REQUIRED**

Start from D:\Project\nifty\nifty. No scheduled task has been installed. Manual selection of a confirmed regular date is required for each run. The first packet and entitlement checks require an authorized operator. The session monitor, prediction scheduling, cutoffs, draining and report generation run inside the application independently of Codex.

## Offline readiness

~~~powershell
Set-Location D:\Project\nifty\nifty
dotnet restore NseMcpApi.slnx
.\Check-NiftySystem.ps1 -Preflight
.\Start-NiftySystem.ps1 -Mode LiveObservation -VerifyBindingOnly -Depth -Futures -Options -ArchiveApproved
~~~

Binding-only composes the configuration then exits before hosting or provider authentication. It does not grant permission or prove entitlement. Inspect [startup details](BEL_V2_Phase06A_StartupGuide.md) and [profile semantics](BEL_V2_Phase06A_LiveObservation.md).

## Before any real connection

- Confirm regular hours against exchange circulars and same-day notices. Do not run on holidays or special sessions. Review the configured calendar each year. The Windows clock must report a synchronized source with a successful sync within 24 hours. The launcher expects English w32tm field names. It fails closed on unrecognized output.
- Obtain separate permission for non-trading data access, SQL retention of candles and observations, local reports, each selected segment and Parquet. Keep credentials in User Secrets. Check the system has no concurrent manual collectors or other applications exceeding account limits.
- Provision an access-controlled D:\MarketDataArchive only after approval. This path was absent at offline inspection. Select -ArchiveApproved only if retention is cleared for all selected data. The script can create a missing directory at live preflight. Check inherited permissions first. The temporary write probe only checks local access. Monitor free space, avoid links and arrange documented retention review.
- Keep the computer powered, awake and connected. Use a local Windows user session. Close an existing Historical or Replay launch before switching. The first trial should use minimal approved scope. Stopping the API manually causes a partial report.

## Approved session commands

The example date is **28 December 2026**. Confirm both NSE segments are operating normally and replace the date if necessary. The following commands are for future operator use only. The first runs local preflight. The second starts the host and can authenticate when the session approaches. Run the second only after reviewing the first. Each switch is an explicit assertion of authorization.

~~~powershell
$run = @{
    Mode = 'LiveObservation'
    RegularSession = '2026-12-28'
    PersistenceApproved = $true
    StopAllAtClose = $true
}
.\Start-NiftySystem.ps1 @run -PreflightOnly
.\Start-NiftySystem.ps1 @run -OpenDashboard
~~~

To include additional authorized feeds, set only the approved entries **before** the two commands above. Do not start a second profile alongside an existing launch.

~~~powershell
$run.Depth = $true
$run.Futures = $true
$run.Options = $true
$run.ArchiveApproved = $true
~~~

## Session checks

~~~powershell
.\Check-NiftySystem.ps1
$root = 'http://127.0.0.1:5193/api/bel/v2'
Invoke-RestMethod "$root/system/status"
Invoke-RestMethod "$root/order-book/status"
Invoke-RestMethod "$root/order-flow/status"
Invoke-RestMethod "$root/liquidity/status"
Invoke-RestMethod "$root/derivatives/status"
Invoke-RestMethod "$root/derivatives/contracts"
Invoke-RestMethod "$root/derivatives/futures"
Invoke-RestMethod "$root/derivatives/coverage"
Invoke-RestMethod "$root/archive/health"
Invoke-RestMethod "$root/archive/statistics"
Invoke-RestMethod "http://127.0.0.1:5193/api/prediction/bel/history?tradingDate=$($run.RegularSession)"
Invoke-RestMethod 'http://127.0.0.1:5193/api/paper-trading/bel/coverage'
~~~

1. Confirm fresh Mode 2 BEL ticks and one measured volume stream. Match NIFTY ticks and both candle intervals to an approved reference. Confirm no off-session bars and check late start coverage.
2. Follow [depth](BEL_V2_Phase03_LiveValidation.md), [OFI](BEL_V2_Phase04_LiveValidation.md) and [liquidity](BEL_V2_Phase05_LiveValidation.md) checklists. Verify actual bid/ask rank mapping, price units, timestamps, continuity, gaps, processing delay and recovery. A subscription count alone proves no entitlement.
3. Follow [NFO checks](BEL_V2_Phase06_LiveValidation.md). Compare real front, next and matched option quotes to independently authorized data. Verify exchange 2 and Mode 3, 379-byte packet offsets, OI refresh versus last trade, changing strikes and partial PCR. No automated Greek polling.
4. Inspect archive accepted versus written, peak queue, failures, disk and integrity. Ensure zero unexplained losses and complete manifests. Follow [capture prerequisites](BEL_V2_Phase05A_LiveCaptureGuide.md). Compare memory over a full session against the synthetic evidence. Stop for source ambiguity, unapproved retention or repeated failures.
5. Check finalized-bar timestamps, warm-up, duplicate keys, decision clocks and abstentions. Review [health](BEL_V2_Phase06A_HealthMonitoring.md) and [report definitions](BEL_V2_Phase06A_DailyResearchReport.md). No real or synthetic trading performance is inferred.

## Shutdown and evidence

~~~powershell
.\Stop-NiftySystem.ps1
Get-ChildItem "$env:LOCALAPPDATA\NiftySystem\reports" -Filter 'BEL-*.json' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1 |
    Get-Content -Raw | ConvertFrom-Json
~~~

Manual stop is optional when StopAllAtClose is set. Reconcile stopped processes, report coverage, manifest checksums, journal and pressure observations. Note absences and collect additional approved sessions before any reliability assessment. Leave Phase 7 pending.
