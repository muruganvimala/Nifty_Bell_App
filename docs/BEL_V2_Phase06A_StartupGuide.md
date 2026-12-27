# Phase 6A · Windows launcher

Run from D:\Project\nifty\nifty in Windows PowerShell. Development uses .NET User Secrets on nifty\NseMcpApi.csproj. Keep machine credentials outside source. The launcher builds with automatic restore because legacy tracked obj files may omit Parquet. Restore the entire solution with dotnet restore NseMcpApi.slnx before development builds. Use the installed .NET SDK, Node, Angular dependencies and the Python .venv. The default Python root is D:\Personal\Project_tut\NiftyLightGBM_App and its Angular workspace is app\frontend. Override with -PythonRoot if relocated.

~~~powershell
Set-Location D:\Project\nifty\nifty
.\Check-NiftySystem.ps1 -Preflight
.\Start-NiftySystem.ps1 -OpenDashboard
.\Check-NiftySystem.ps1
.\Stop-NiftySystem.ps1
.\Start-NiftySystem.ps1 -Mode Replay
.\Stop-NiftySystem.ps1
~~~

Historical is the default. Replay starts the same offline services with a distinct status mode. Select replay date and time in the existing dashboard. Replay does not automatically import archives or run inference. The launcher does not install tasks or run on boot. Stop before switching profiles.

| Order | Process | Loopback verification |
|---|---|---|
| 0 | API check-only composition root, no hosted service | SQL Express DESKTOP-8IQS2SO\SQLEXPRESS123, NiftyMarketData, exact six EF IDs, credential presence and TOTP validation |
| 1 | .venv\Scripts\python.exe -B -m uvicorn src.inference_api:app | 8000 /health, original hash |
| 2 | src.bel_api:app | 8188 /health, direction and risk hashes |
| 3 | src.bel_early_api:app | 8190 /health, A and B hashes |
| 4 | dotnet NseMcpApi.dll | 5193 /api/bel/v2/system/status |
| 5 | Node, Angular CLI serve with proxy.conf.json | [4200](http://127.0.0.1:4200/), dashboard HTML and proxied system status |

Model baselines come from [the audit](BEL_V2_Architecture_Audit.md). The two new BEL health handlers exercise existing cached artifact and feature validators. No model invocation is necessary for startup health. The Angular production build is separate from local dev serving.

NiftySystem.Common.ps1 manages per-user launcher state in %LOCALAPPDATA%\NiftySystem. A named mutex serializes start and stop. Each managed service records port, PID and SHA-256 identity of executable, creation time and command line. Virtual environment child identities are checked separately. The launcher reuses compatible listeners, refuses conflicting ones and cleans up only newly started processes on failure. Stop verifies identities and asks the API to drain through a run-specific local stop file. It leaves unrelated or unverifiable processes alone. Protect this directory with the user's Windows ACLs. If the state file is lost, inspect process ownership manually. Never kill a process by port alone.

## Phase 6A change inventory and evidence

- Added Start-NiftySystem.ps1, Stop-NiftySystem.ps1, Check-NiftySystem.ps1 and NiftySystem.Common.ps1.
- Added nifty/ObservationProfile.cs, nifty/ObservationMonitor.cs, Application/ObservationReport.cs, Infrastructure/ObservationSignals.cs and Tests/ObservationTests.cs under the existing projects. Extended Program.cs, Hubs/MarketHub.cs, SmartApiLiveCollectorService.cs, BelLiveCollector.cs and BelDerivativesService.cs.
- Updated NiftyPrediction.Tests.csproj, LiveCandleAggregationTests.cs, BelPaperRehearsalTests.cs and BelArchiveBenchmark.cs. Updated Python src/bel_api.py, src/bel_early_api.py and app/frontend/proxy.conf.json. Created the five Phase06A guides and updated the progress tracker and roadmap.
- Restore and Release build succeeded with zero warnings and errors. The full .NET suite passed 264 tests including EF HasPendingModelChanges checks, read-only SQL compatibility and existing isolated rehearsal. Python passed 434 tests and 163 subtests. Angular passed 32 tests in eight files and the production build. [Health, soak and security](BEL_V2_Phase06A_HealthMonitoring.md) and [daily outcomes](BEL_V2_Phase06A_DailyResearchReport.md) give verification details.
- SQL retained six migrations, 82,228 candles, 12 predictions and zero paper signals. SHA-256 checks of 218 Python model and dataset files showed zero differences. All five serving models matched the recorded baselines. No real provider session or broker order was started.

The launcher is for local research. Do not expose these development servers to the network. Check [the live runbook](BEL_V2_Phase06A_LiveValidationChecklist.md) before any collection.
