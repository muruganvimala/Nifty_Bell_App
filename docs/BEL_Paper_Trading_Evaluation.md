# BEL paper journal evaluation

**Observation only. No unseen live session or profitability claim.** Existing BEL-EARLY-1M-V1 Target A and B thresholds are null. NO_TRADE remains the expected decision. Simulated wins and losses in tests use fixtures.

## Metric definitions

Each completed horizon is evaluated separately. A positive outcome is a strictly lower close relative to the signal close. This measures short-direction performance, distinct from the training labels for an ATR breach or a minimum percentage fall. A predicted positive is an actual simulated entry. Abstentions count as predicted negatives where the outcome is observable.

- Total signals counts journal events. Evaluated signals require a valid mark at the requested horizon. Evaluated trades also require an entry.
- Precision and win rate both equal positive short returns divided by evaluated trades. Recall divides those hits by all observed declines including missed declines. Flat closes are negatives.
- False-alarm rate divides losses by observed non-declines. False alarms per session divides losses by distinct observed sessions at the horizon.
- Average and median fractional returns and maximum adverse excursion use entered trades only. Missing denominators return null. An expired trade can contribute a completed earlier mark.
- Overall uses ten minutes. Each horizon is also grouped by signal time in IST before noon, noon to 13:59 and 14:00 onward, and majority direction of NIFTY, BANKNIFTY and PSE with mixed and unavailable groups.
- Adjacent signals overlap. These are hypothetical reference returns with no execution or cost model. Avoid treating all windows as independent. Current reports load all journal rows for aggregation. Reassess paging and aggregation cost as sessions accumulate.

## Automated verification

| Check | Result |
|---|---|
| .NET Release solution build | Passed, zero warnings and errors |
| .NET full suite | 118 passed, zero skipped |
| Python pytest | 429 passed, 163 subtests passed |
| Angular npm test | 32 passed in 8 files after HTTP fixture correction |
| Angular npm run build | Passed |
| EF model compared to generated snapshot | No pending model changes |
| Migration application | Pending, no SQL changes |
| Broker orders | None |

Tests cover contiguous future-only bars, gaps, duplicate outcomes and signals, partial inputs, calendar cutoffs, expiry, signed returns, excursions, abstentions and recall, EF InMemory persistence, controller results, SignalR group/event names with a fake hub, worker model outage and dashboard refresh. Live SQL Server constraints, network delivery and real market sessions remain unverified. No model was trained or deployed.

## SHA-256 integrity

| Model | Before | After |
|---|---|---|
| NIFTY V1 | 93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170 | 93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170 |
| BEL direction | a2ce01c54dc20c20559c825c31f36c0f4d77c211fb26b7fb706e9fde29e3ab4b | a2ce01c54dc20c20559c825c31f36c0f4d77c211fb26b7fb706e9fde29e3ab4b |
| BEL risk | 50893a9f08ac62f1aa7d3ca6815d34a66854676564209d8a046687a40c433461 | 50893a9f08ac62f1aa7d3ca6815d34a66854676564209d8a046687a40c433461 |
| BEL minute A | c7b3c449731a6de98495a45a9a7a22f2279fc3b4b5d78235dfa41be13de8cc88 | c7b3c449731a6de98495a45a9a7a22f2279fc3b4b5d78235dfa41be13de8cc88 |
| BEL minute B | d7c8c78b45387b853839dfb0e3672bdbb5f5c33ffd90f46b9a0ca9bb1fa58fff | d7c8c78b45387b853839dfb0e3672bdbb5f5c33ffd90f46b9a0ca9bb1fa58fff |

## File inventory

- Domain adds BelPaperSignal.cs. Application adds BelPaperRules.cs and BelPaperMetrics.cs and carries the existing buying pressure through BelEarlyWarningService.cs without changing public warning serialization.
- Infrastructure adds BelPaperJournal.cs, updates BelLiveCollector.cs and MarketDataDbContext.cs, and includes 20261226125046_AddBelPaperSignals.cs, its Designer.cs and MarketDataDbContextModelSnapshot.cs.
- API adds Controllers/BelPaperController.cs and updates Hubs/MarketHub.cs and Program.cs. Tests add BelPaperTests.cs and update NiftyPrediction.Tests.csproj.
- Angular adds bel-paper.component.ts and bel-paper.component.spec.ts. Updated proxy.conf.json, market-feed.service.ts, market-dashboard.component.ts, market-dashboard.component.html, market-dashboard.spec.ts and market-interval.spec.ts.
- Documentation includes this evaluation, [design](BEL_Paper_Trading_Design.md), [usage](BEL_Paper_Trading_Usage.md) and [SQL review script](AddBelPaperSignals.sql).
