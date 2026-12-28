# BEL V2 · Live observation runbook

**LIVE_VALIDATION_PENDING · NO_TRADE.** This supplements, and does not
replace, the approved [Phase 6A operator checklist](BEL_V2_Phase06A_LiveValidationChecklist.md)
and [session controls](BEL_V2_Phase06A_LiveObservation.md). No live
collection is authorized by this document.

## Before an approved session

**Local gates on 28 December 2026.** SQL and the secret-presence check passed.
The clock synchronization check passed at inspection. The local holiday list
contains 15 entries for 2026 only. Verify the exchange calendar and exceptional
sessions before every authorization. Supply a reviewed holiday configuration
for a new year before running in it. The launcher rejects an unconfigured year.
The approved archive location must be provisioned separately at
`D:\MarketDataArchive`. It was absent despite 208.8 GiB free on D. No retention
permission or writable ACL was inferred. Live preflight probes write access
and requires at least 5 GiB or the higher configured minimum for archives.
The database driver reported TLS 1.0 on the local SQL instance. Review server
and driver protocol support before operational deployment.

Configuration-only check, with no API host or provider connection started:

```powershell
Set-Location D:\Project\nifty\nifty
.\Start-NiftySystem.ps1 -Mode LiveObservation -VerifyBindingOnly -Depth -Futures -Options -ArchiveApproved -Prospective
w32tm /query /status
Get-PSDrive D
Test-Path -LiteralPath D:\MarketDataArchive -PathType Container
```

The full selection reserved at most 30 token-mode slots in the binding check.
Reconcile two planned sockets with other clients and the actual account limits.
This is a planning bound. Do not infer active quota, entitlement or successful
subscriptions. Greek polling remains disabled. Do not infer missing IV.

An operator must confirm the exchange's same-day regular session, calendar and
clock synchronization; provider entitlements; permitted SQL and report
retention; archive rights for every selected source; other applications'
socket and subscription use; archive ACLs, capacity and retention. The
application cannot verify account-wide usage or contractual permissions.
Provision an approved archive path separately. Do not select an unapproved
source. Stop for denial, unknown permissions, stale data, sustained drops or
write failures. Do not synthesize missing observations.

The following is an operator template, **not an authorization**. Replace the
date only after confirming a valid regular session and obtaining explicit
approval. `Prospective` requires approved depth and archive; Futures and
Options are optional and require their own permissions. Do not stop or
replace another user's existing services.

```powershell
Set-Location D:\Project\nifty\nifty
$run = @{
    Mode = 'LiveObservation'
    RegularSession = 'YYYY-MM-DD'
    PersistenceApproved = $true
    Depth = $true
    ArchiveApproved = $true
    Prospective = $true
    StopAllAtClose = $true
}
# Add $run.Futures = $true and/or $run.Options = $true only if approved.
.\Start-NiftySystem.ps1 @run -PreflightOnly
# Only after preflight and all approvals succeed:
.\Start-NiftySystem.ps1 @run -OpenDashboard
```

Preflight checks local configuration, not actual entitlement. It may probe
the selected report and archive directories. Stop if it fails. A dated
assertion expires; this does not schedule future sessions.

## Unattended alternative to manual startup

Use Windows PowerShell under the same interactive Windows account as the
User Secrets. Keep the machine awake, signed in and on power. Use only one
startup path. The following first command previews a day, without registration.
Run the scheduling command **only after separate approval for that date**.
Each authorized date gets its own one-shot task. No automatic next-day approval.

```powershell
Set-Location D:\Project\nifty\nifty
$day = Read-Host 'Approved regular NSE date (yyyy-MM-dd)'
.\Invoke-BelObservationDay.ps1 -RegularSession $day -PlanOnly
$approved = @{ RegularSession=$day; EntitlementsConfirmed=$true; ArchiveApproved=$true; PersistenceApproved=$true }
# Add $approved.Futures=$true and $approved.Options=$true only if individually cleared.
.\Invoke-BelObservationDay.ps1 @approved -Schedule
Get-ScheduledTaskInfo -TaskName "BEL-Research-$day"
```

To revoke before startup use `Disable-ScheduledTask -TaskName "BEL-Research-$day"`.
For a manual supervised start of this same wrapper between 08:55 and 09:15
IST omit `-Schedule`. It refuses stale launcher state, runs the existing
preflight, logs health every 30 seconds and checks the post-close report.
The Phase 15 connection gate now opens at 09:15 IST rather than the older
two-minute pre-open allowance. No new session starts at or after 15:30.
The existing finalization grace and 15:32 shutdown remain. Graceful drain can
outlast the close. An early exit, timeout, failed integrity check or missing
report needs investigation. Never relabel a partial day as complete.

## During and after the session

```powershell
.\Check-NiftySystem.ps1
$root = 'http://127.0.0.1:5193/api/bel/v2'
Invoke-RestMethod "$root/system/status"
Invoke-RestMethod "$root/order-book/status"
Invoke-RestMethod "$root/order-flow/status"
Invoke-RestMethod "$root/liquidity/status"
Invoke-RestMethod "$root/derivatives/coverage"
Invoke-RestMethod "$root/archive/health"
Invoke-RestMethod "$root/archive/statistics"
Invoke-RestMethod "$root/model-status"
Invoke-RestMethod 'http://127.0.0.1:5193/api/paper-trading/bel/coverage'
```

Reconcile against an independently authorized source: NIFTY and BEL ticks,
Mode 2 volume and candles; five levels, OBI, OFI and liquidity; available
futures, option legs, OI, PCR and IV; exchange, reception, processing,
prediction and delivery clocks. Verify SignalR delivery and reconnect,
subscription restoration, deduplication, queues, disk, drops and archive
draining. Unavailable data stays unavailable. Follow the detailed Phase 3–6
checklists linked from the approved runbook.

For an operator stop, verify ownership and run `.\Stop-NiftySystem.ps1`.
The application writes the daily JSON report at orderly shutdown. Only the
dated wrapper invokes the [post-close evaluator](BEL_V2_ProspectiveValidation.md)
automatically. Direct launcher users must run that step separately.

```powershell
$reports = Join-Path $env:LOCALAPPDATA 'NiftySystem\reports'
Get-Content "$reports\BEL-Research-$day.jsonl" -Tail 3
Get-ChildItem $reports -Filter "BEL-*.json"
Get-Content "$reports\CAL01-prospective\review.json" -Raw | ConvertFrom-Json | Select-Object decision,qualification,included,incomplete,reserved
```

Reconcile manifests, dropped counts, queue drain and missing ranges before
accepting any day. A task preview or a recorded review is not proof of live
completeness. No observation task was registered during offline verification.
