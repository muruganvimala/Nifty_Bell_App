# BEL V3 Phase 2A – Effective-dated NSE trading calendar

Updated 2026-12-29. Offline verification using the independent audit as the baseline.

## Calendar and sources

One compiled calendar table is shared by the .NET embedded resource, Python and Angular. Regenerate or compare the three copies with `tools/compile_nse_sessions.py <Python-project-root> [--check]`. The verified date range covers December 2024 through December 2027, including known holidays and published special sessions. Dates outside the table and unpublished special-session timings fail closed.

| Schedule | BEL continuous trading (IST) | Other cash / index observation envelope | Equity derivatives |
|---|---|---|---|
| Before 2026-08-03 | 09:15–15:30 | 09:15–15:30 | 09:15–15:30 |
| 2026-08-03 through 2026-12-06 | 09:15–15:15 | 09:15–15:30 | 09:15–15:40 |
| From 2026-12-07 | 09:15–15:30 | 09:15–15:30 | 09:15–15:45 (expiring index contracts 15:30) |
| 2026-11-08 special session | 14:20–15:15 | 14:20–15:30 | 14:20–15:40 |

The auction order-entry/matching interval is represented separately from continuous trading. Index hours denote an observation envelope, with actual provider publication cadence still unverified. The BEL CAS1 eligibility rule uses the audited F&O cohort and observed historical schedule. Archived daily exchange eligibility flags were unavailable. Other cash symbols with unknown eligibility during CAS1 have an unavailable session. The 2027 Muhurat session has been announced for October 29 and its hours remain unverified. Future special-session amendments require a calendar update.

Official source references (exchange circulars and FAQs).
- [2025 cash holidays CMTR65587](https://nsearchives.nseindia.com/content/circulars/CMTR65587.pdf)
- [2026 cash holidays CMTR71775](https://nsearchives.nseindia.com/content/circulars/CMTR71775.pdf), [January holiday amendment CMTR72260](https://nsearchives.nseindia.com/content/circulars/CMTR72260.pdf)
- [2025 budget CMTR65729](https://nsearchives.nseindia.com/content/circulars/CMTR65729.pdf), [2025 Muhurat CMTR70319](https://nsearchives.nseindia.com/content/circulars/CMTR70319.pdf)
- [CAS introduction and timings](https://nsearchives.nseindia.com/web/mediaattachment/2026-10/FAQs_on_Closing_Auction_Session_CAS_in_the_CM_and_changes_in_FO_Segment_ver3_20261023220345.pdf)
- [CAS revision effective December 7](https://nsearchives.nseindia.com/web/mediaattachment/2026-11/FAQs_for_CM_and_FO_FOR_CAS_2.0_20261109152618.pdf)
- [2026 special cash session CMTR76941](https://archives.nseindia.com/content/circulars/CMTR76941.pdf), [derivatives FAOP76940](https://archives.nseindia.com/content/circulars/FAOP76940.pdf)
- [2027 cash holidays CMTR78111](https://nsearchives.nseindia.com/content/circulars/CMTR78111.pdf), [2027 derivatives holidays FAOP78112](https://nsearchives.nseindia.com/content/circulars/FAOP78112.pdf)

## Implementation references

Relative to .NET root, unless identified as Python/Angular.

| Area | Files and code references |
|---|---|
| Calendar | backend/NiftyPrediction.Application/NseCalendar.cs:29–78, nse-sessions.json, Application.csproj resource; tools/compile_nse_sessions.py |
| Historical | Infrastructure/SmartApiHistoricalCandleClient.cs:192, Application/HistoricalBackfill.cs, nifty/Controllers/BelCollectionController.cs |
| Gaps and coverage | Infrastructure/BelGapRecovery.cs:14–20, Application/ObservationReport.cs, SessionCoverage.cs |
| Prior session and same-clock volume | Application/BelMovementService.cs:24–26,79–86,130–135; filter continuous minutes and require exact complete grid, match clock slots |
| Features and decision | Application/BelMarketRegimeCalculator.cs, BelMarketRegimeService.cs, BelEarlyWarningService.cs, BelV2FeatureService.cs:70, BelPressure.cs, BelSignalDecisionService.cs, BelPaperRules.cs, BelBreakoutTrapService.cs, BelSuddenMovement.cs; Infrastructure/BelMinuteModel.cs, BelPredictionService.cs |
| Feeds and shutdown | Infrastructure/BelLiveCollector.cs, SmartApiLiveCollectorService.cs, SmartApiMarketDepthParser.cs, BelMarketDepthService.cs, ObservationSignals.cs, BelDerivativeInstrumentResolver.cs; Application/Derivatives.cs, LiveCandleAggregation.cs; nifty/ObservationMonitor.cs, ObservationProfile.cs; Invoke-BelObservationDay.ps1 |
| Python | src/nse_sessions.py, src/bel_v2/features/matrix.py:108, outcomes.py:21, movement/labels.py, prospective.py and collection/replay helpers; src/bel_baseline.py, bel_api.py, bel_early.py and existing historical helper scripts |
| Angular | app/frontend/src/app/nse-session.ts, market.ts, market-feed.service.ts, market-dashboard.component.ts/html, market-chart.component.ts, bel-intelligence.ts and bel-intelligence.component.ts/html |
| Tests | backend/NiftyPrediction.Tests/EffectiveCalendarTests.cs, BelDerivativeTests.cs, Python tests/test_nse_sessions.py, test_bel_movement.py, Angular nse-session.spec.ts |

NIFTY V1's original feature schema, model time-window and inference rules are retained. Fixed numeric capacities and lookbacks that are independent of expected session slots are retained.

## SQL reconciliation

Independent read-only query and vectorized calculation over 122 observed BEL dates.

| Metric | Old nominal grid | Effective-dated grid |
|---|---:|---:|
| Expected 1m slots | 45,750 | 44,475 |
| Stored 1m rows | 44,310 | 44,310 |
| Stored continuous 1m rows | — | 44,225 |
| Missing continuous 1m slots | 1,440 apparent | 250 |
| Additional late 1m rows | — | 85 |
| Shortened dates | 0 recognized | 85 |
| Expected continuous 5m slots | 9,150 | 8,895 |
| Stored continuous 5m slots | — | 8,895 |
| Missing continuous 5m slots | 183 apparent | 0 |
| Additional late 5m rows | — | 72 |

The 250 missing observed-date minutes are July 1, 09:15–13:24 IST. The 85 late one-minute rows and 72 late five-minute rows remain in SQL. The November 8 special session is independently scheduled but missing from stored BEL dates (55 additional expected continuous minutes if auditing that session); it is outside the 122 observed-date reconciliation.

## Feature eligibility

Independent in-memory calculation over frozen R01 decision timestamps and the SQL candle grid found 121 complete observed BEL sessions out of 122. Complete immediately preceding sessions can supply prior high/low for 37,415 of 38,050 decisions compared with 11,360 populated values in frozen R01. Same-clock reference coverage rises from 13,190 to 37,370 eligible decisions using the existing two-reference minimum and 14-day lookback. These are availability calculations and do not constitute a rebuilt feature dataset or model evaluation.

Examples of restored previous-session values from SQL.

| Decision date | Prior session | Eligible bars | High | Low |
|---|---|---:|---:|---:|
| 2026-08-04 | 2026-08-03 | 360 | 392.25 | 388.00 |
| 2026-12-07 | 2026-12-04 | 360 | 424.95 | 417.40 |

July 2 lacks a complete July 1 history. November 9 lacks November 8 history. Earlier valid sessions are not substituted as the immediately preceding session. Tests cover exchange-clock alignment, missing slots, duplicate rejection, truncated-prefix parity and shortened-session label boundaries.

## Integrity

SQL counts before/after match the independent pre-live audit.

| Table | Before | After |
|---|---:|---:|
| MarketCandles | 82,228 | 82,228 |
| MarketCollectionStatuses | 2 | 2 |
| MarketLiveCollectorStatuses | 1 | 1 |
| PredictionHistory | 12 | 12 |
| BelPaperSignals | 0 | 0 |
| __EFMigrationsHistory | 6 | 6 |

Protected tree digests (same sorted path plus file SHA-256 method as independent audit) are identical before and after.
- Python data, 183 files: 81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4
- Python models, 10,143 files: add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c

Provider calls, live collection, migrations, database writes, dataset rebuild, retraining, threshold changes and orders executed in Phase 2A: zero. Research inference and abstention policy remains in force.

## Limits and Phase 2B

The schedule is bounded to the verified date years and current published amendments. Historical daily eligibility, exact index dissemination and any new special sessions require authoritative input. The corrected calendar does not requalify frozen research models or create an upgraded feature dataset. Live timing, collector reconnection and actual special-session operation still require authorized validation. Phase 2B can use the corrected session population for historical coverage and quality planning. No Phase 2B work is included here.

## Verification results

| Check | Result |
|---|---|
| Initial targeted .NET suite | 37 passed |
| Final .NET Release functional suite (including calendar and read-only SQL) | 290 passed, 0 failed, 1 skipped |
| Release build | Success, zero errors and warnings |
| Python tests | 426 passed and 163 subtests passed, including existing local synthetic archive fixtures |
| Python integration_tests | 57 passed |
| Python targeted calendar/features/movement/prospective tests | 18 passed, 2 optional fixtures skipped in the targeted run |
| Angular targeted calendar tests | 5 passed |
| Angular complete suite | 42 passed |
| Angular production build | Success |
| Three generated calendar copies | Consistency check passed |

During development, the derivative prior-close fixture required an updated UTC timestamp at the actual derivative close, and a movement test required a valid trading date instead of Christmas. A JSON comparison checks causal feature parity including dictionary contents. The final functional .NET suite excludes performance-only ArchiveLoad, LiquidityBenchmark, SyntheticFlowBenchmark and DerivativeBenchmarkArchiveAndNotifications cases. The isolated paper journal rehearsal was skipped because it requires a database write environment. No authenticated or live provider tests were performed.
