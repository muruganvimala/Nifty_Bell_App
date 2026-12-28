# Phase 10 | prospective validation checklist

**LIVE_VALIDATION_PENDING · DATA_COLLECTION_REQUIRED.** No authenticated provider operations were run. No genuine historical depth, flow, liquidity or derivatives data was available for evaluation.

1. Only in an authorized Phase 6A LiveObservation session, check the existing regime and movement live gates and BelV2:Traps. Defaults are Enabled true, Live, SignalR and Archive false. Live archive capture also requires the existing archive gate. Confirm /api/bel/v2/traps/status and upstream health.
2. Check continuity from open, warm-up, measured volume, actual level availability and missing previous-day levels. Compare exchange, receipt, decision, alert and client timestamps. Do not use SQL proxy lead as live latency.
3. Verify OBI, OFI, opposite-side depth losses, replenishment, absorption and fresh futures evidence against original packets. Inspect stale, partial, reset and expiry cases. Missing groups stay null. Quotes do not identify who traded.
4. Monitor the MarketHub BEL group for BelTrapRisk, BelTrapConfirmed and BelBreakoutConfirmed. Deduplicate by event ID and transition. Both modes may flag the same minute. Check for drops, subscriber delays and restarts. The in-memory buffer holds at most 375 rows. A restart loses active tracks.
5. Verify BEL-TRAP-1 manifests for breakout_trap_features and breakout_trap_events. Event packets contain the whole decision row when any event changes. Filter by Changed. Isolated synthetic .NET writing and Python readback passed. Compare live playback, session close and invalidations independently.
6. Freeze study settings before collecting unseen sessions. Measure advance hits and false alerts separately from confirmations. Preserve abstention, model decisions and the journal. Phase 11 can consume the offline interfaces once authorized. No Phase 11 implementation or ML training was started.
