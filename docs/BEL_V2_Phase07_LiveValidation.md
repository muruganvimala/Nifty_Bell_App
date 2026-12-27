# BEL regime observation checklist

**LIVE_VALIDATION_PENDING · DATA_COLLECTION_REQUIRED** as of 28 December 2026. No live feed was started. No real depth or derivatives archives were available for the historical sample. Historical SQL_CLOSE_PROXY uses bar end for receipt and availability because original ingestion times are unavailable. Prefix equality verifies chronological calculations only.

## Offline evidence

Both market_regime_features and market_regime_transitions were written as isolated physical Zstandard Parquet fixtures with manifests and read back through .NET and Python/PyArrow. These fixtures are synthetic and separate from D:\MarketDataArchive. Preserve exchange time, received time, AvailableAtUtc, feature version, source, quality and capture mode. Treat live ReceivedUtc as regime worker receipt after context lookup. Inspect nested feed timestamps for original quote timing.

## Authorized future observation

1. Keep BelV2:MarketRegime development defaults Enabled and Historical true, Live, SignalR and Archive false. Live observation also requires the live profile. Archival requires both archive gates. Confirm /status before any separately authorized session. Check the NSE calendar and host clock.
2. Verify finalized minute events, measured volume, prefix completeness and decision latency. Investigate every drop or unavailable state. FreshSeconds defaults to 5 and Development uses 10. Compare exchange, receipt and availability times to decision times. Include delayed data, session rollover, restart, duplicate and gap tests. Confirm persistence starts from actual observations.
3. Check synchronized index coverage including Defence. Measure independent coverage of OBI, OFI and acceleration, liquidity loss and replenishment, spread and absorption, futures basis, fresh OI and positioning, PCR, IV changes and skew. Preserve nulls and inspect nested quality flags. Do not infer that every subfield exists from group coverage.
4. Subscribe to MarketHub's BEL group and compare BelRegimeChanged, BelRegimeTransitionDetected and BelRegimeStatusChanged with the observation history. Check PublishSeconds (default 5), dropped messages, reconnect and archive readback. Throttling can suppress notifications. Events are not a durable history.
5. Freeze rules before collecting fresh sessions. Compare prediction windows with identical eligibility, measure misses, false positives, stability and coverage by session, and retain unfiltered results. Independent prospective evidence is required before adopting any filter. Current result remains research only with existing NO_TRADE unchanged.

Phase 8 may use the offline interfaces for planning once separately requested. Real advanced-feature modeling requires data collection first.
