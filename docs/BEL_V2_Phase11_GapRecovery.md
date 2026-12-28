# Phase 11 · Gap recovery plan

1,440 missing UTC minute starts across observed dates. July 1 lacks 250 starts. Another 85 dates lack 14 each around 15:15–15:29 IST. This concentration suggests a systematic coverage problem. It does not establish why the provider or import missed them. One isolated later bar cannot repair an interrupted prefix. Compare gaps.csv against the exchange calendar including holidays, special sessions and omitted dates before deciding what to fetch.

Plan only from the .NET root in Development with the existing SQL settings:

```powershell
dotnet run --project nifty/NseMcpApi.csproj --no-launch-profile -- --Observation:Mode=Historical --SmartApi:HostedCollectorEnabled=false --BelGap:Day=2026-07-01
```

The existing Release DLL returned 250 missing starts for this dry run. No provider request. The CLI exits before hosting. Only completed configured trading dates qualify. Check the configured holiday list against the exchange schedule separately. The tool assumes 375 minutes and is unsuitable for special sessions.

A later, separately authorized operator must explicitly pass the apply switch to request one day. Resolve BEL NSE dynamically and use the existing historical source with authentication, rate limits, retry and provider restrictions. Process one verified day at a time. Keep only unique, validated, finalized missing minute starts with real volume. Existing repository duplicate checks and transaction protect stored bars. Stop on provider restrictions or unresolved gaps. Replan, compare coverage, validate overlapping five-minute aggregates and generate a new release. Never interpolate candles or derive missing depth, derivatives or OI from OHLCV.
