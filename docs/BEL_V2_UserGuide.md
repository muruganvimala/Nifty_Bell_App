# BEL V2 · User guide

**RESEARCH_ONLY · NO_TRADE.** Results are not trading instructions. No
research policy has qualified. Historical probabilities do not establish
prospective reliability.

From `D:\Project\nifty\nifty`, the launcher supports Historical
(default), Replay and separately authorized LiveObservation. Review process
ownership before starting or stopping anything on a shared machine.

```powershell
Set-Location D:\Project\nifty\nifty
.\Check-NiftySystem.ps1
.\Check-NiftySystem.ps1 -Preflight
.\Start-NiftySystem.ps1 -Mode Historical -OpenDashboard
.\Check-NiftySystem.ps1
```

Confirm six healthy listeners. Ports 8000, 8188, 8190 and 8193 serve NIFTY,
BEL five-minute, BEL one-minute and frozen V2 research inference. The .NET
API uses 5193 and Angular uses 4200. The launcher owns CAL01 now. Do not
start a duplicate sidecar. For another machine with the original research
environment, install the additional pinned dependencies once from the ML root.

```powershell
Set-Location D:\Personal\Project_tut\NiftyLightGBM_App
.\.venv\Scripts\python.exe -m pip install --no-deps -r requirements-bel-v2.txt
.\.venv\Scripts\python.exe -B -m src.bel_v2.prospective --verify
```

Open `http://127.0.0.1:4200/bel-intelligence`. Select a date and decision
minute to inspect completed candles, features, research estimates and
abstentions. Missing book or derivatives observations remain unavailable.
Replay uses `.\Start-NiftySystem.ps1 -Mode Replay` after the previous profile
has been safely stopped; it does not automatically import an archive.

The launcher manages its own processes; use `.\Stop-NiftySystem.ps1` only
after confirming its recorded processes belong to your run. It must not be
used to stop another user's work. See the existing
[startup guide](BEL_V2_Phase06A_StartupGuide.md) and
[dashboard guide](BEL_V2_Phase14_Dashboard.md).

Live operation has additional requirements in the
[live runbook](BEL_V2_LiveObservation_Runbook.md). Selecting Live in Angular
does not grant permission, change the host profile or start a collector.
Inspect current system health separately from historical model review. For
24 December replay use the 1m Trap overlay at 14:56 and 14:57 IST.

## Sync Missing Data � BEL V3 (2026-12-31)

Use **Sync Missing Data** on BEL Intelligence or Market Data. Select Today, last 7/30 days, custom dates, or all missing since the last successful sync, and the required symbol/interval pairs. Click **Preview** first: this reads SQL only and lists missing versus invalid completed candles.

After checking the scope, confirm historical access/SQL repair authorization and the account's registered IP/entitlement, then click **Start authorized sync**. Progress, repaired/inserted rows, failures and history remain visible in the modal. Closing it does not cancel collection. Use **Cancel safely** or explicitly authorize **Resume this exact scope** after interruptions. Fix an IP/authentication/403 problem before resuming; the application does not bypass provider restrictions.

Valid SQL records are preserved. Repaired originals and actual availability timestamps are archived. Features and eligible V3 research outputs are recalculated retrospectively; they never become original live predictions. Charts refresh while preserving date/mode/horizon. No depth, OFI, OI, IV or volume is fabricated. RESEARCH_ONLY / NO_TRADE always applies.

Startup gap detection is enabled; automatic recovery is disabled by default. Configuration, routes, safeguards and evidence: [Market Data Sync](BEL_V3_MarketDataSync.md). Keep the local job/provenance directory in backups. A prepared repair without a commit marker needs review before resume.
