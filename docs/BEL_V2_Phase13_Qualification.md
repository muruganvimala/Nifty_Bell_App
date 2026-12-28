# Phase 13 · Qualification and integration

**NO_TRADE · DATA_COLLECTION_REQUIRED.** Zero policies qualified. No 70%, 80% or 90% precision claim is supported. R01 is previously inspected research data. Keep activation off. The [calibration report](BEL_V2_Phase13_Calibration.md) and [threshold analysis](BEL_V2_Phase13_Thresholds.md) describe the evidence.

Freeze the CAL01 plans for prospective comparison. Prioritize base formation and range expansion because they have measurable event support, despite the false alarms. Collect at least 30 genuinely new regular sessions under separate approval before a new review. Require the support gates and session interval floors again, additional dates for rare events, missingness and drift checks, and verified arrival timestamps. Thirty dates alone do not qualify anything. No automatic promotion.

## Runtime

The Python service reads pinned plans, schema and model digests. It uses the Phase 12 research loader with exact input order. It never accepts caller model paths. Start only on loopback from the Python root with the existing research dependencies plus FastAPI and Uvicorn. The verification environment used the project venv and its isolated Phase 12 XGBoost and CatBoost dependencies on PYTHONPATH.

```powershell
python -m uvicorn src.bel_v2.calibration.api:app --host 127.0.0.1 --port 8193 --no-access-log
```

From the .NET root, use Development User Secrets for existing SQL access. Historical mode disables collector startup.

```powershell
$env:DOTNET_ENVIRONMENT='Development'
$env:ASPNETCORE_ENVIRONMENT='Development'
dotnet run --project nifty/NseMcpApi.csproj --no-launch-profile -- --Observation:Mode=Historical --urls http://127.0.0.1:53847
```

```powershell
$root='http://127.0.0.1:53847/api/bel/v2'
Invoke-RestMethod "$root/model-status"
Invoke-RestMethod "$root/performance"
Invoke-RestMethod "$root/calibration"
Invoke-RestMethod "$root/predict" -Method Post -ContentType application/json -Body '{"symbol":"BEL","target":"base_5","label":1,"asOfUtc":"2026-12-24T07:02:00Z"}'
```

Use the exact minute end. Earliest accepted date is November 25, 2026, after selection. Binary tasks use label 1. Direction uses 0/1/2 for DOWN/SIDEWAYS/UP. Model status lists all plan keys. Empirical precision and coverage in a prediction come from selection only. Aggregate GET metrics include evaluation evidence. Missing prerequisites return UNAVAILABLE. Invalid targets return 400. A successful research estimate is separate from the decision. The trusted allowlist pins target, class, horizon, threshold, release and model hash. No current plan can emit WATCH, EARLY_WARNING or HIGH_CONFIDENCE_RESEARCH. Those branches are tested with hypothetical qualified input only.

Phase 6A authorization, archive approval, active upstream features and BelV2:Decisions:Observe are all required for prospective capture. Observe and SignalR default false. BelV2:Decisions:Targets defaults to VOLATILITY_EXPANSION_range_atr_5 and base_5. The bounded worker publishes BelResearchDecision to the existing BEL MarketHub group only when enabled. The bel_v2_decisions archive records research results and abstentions using BEL-CAL-1. Duplicate suppression uses ordered observation time and distinct targets within the worker session. Restart replay and real clock freshness remain live-validation items. Monitor Drops and upstream gaps. HTTP reads never write the archive.

## Historical HTTP verification

The local Release API exposed 74 V2 paths. Four new endpoints returned 200. Calibration returned 481 evaluation rows, performance 71 plans. All following December 24 checks returned NO_TRADE and matched saved fold output after calibration to within 1e−8.

|UTC minute end|Target|Score|
|---|---|---:|
|07:16|5m ATR expansion|0.497107|
|07:02|5m base|0.647011|
|07:11|15m SIDEWAYS|0.309377|
|07:16|5m percentage fall excursion|0.030103|
|07:04|5m ATR bear trap|0.068502|

Disabled observation, warm-up and future timestamps yielded UNAVAILABLE. Unknown target returned 400. Both services were stopped. No live collection, provider access, orders or migrations. Phase 14 has not started.

Release build passed with zero warnings or errors. All 302 .NET tests and 473 Python tests plus 163 subtests passed. Isolated fixtures verified deduplication, two target abstentions, SignalR delivery and Python readback. All 4,974 WF01R members and the full R01 inventory were verified again after evaluation.
