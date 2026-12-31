# BEL-V3-1M-R01 end-to-end integration verification

2026-12-31 | OFFLINE_VERIFIED | RESEARCH_ONLY | NO_TRADE

## Execution and isolation

All six services were initially stopped, before the 08:55 IST authorized session. The existing Historical launcher started its required dependencies with live collectors disabled. The .NET API and research Python service loaded the new routes and verified model manifests. No broker authentication or collection occurred. All six owned Historical services were stopped after verification. Existing task BEL-Research-2026-12-31 remains Ready, one unchanged trigger at 08:55 IST.

Added GET `/api/bel/v3/minute-research/session?tradingDate=yyyy-MM-dd` using one historical feature prefix and sequential actual model inference, and reused GET `/api/bel/v3/minute-research?asOfUtc=...`. New `ReplayBelMinute` hub method delivers `BelMinuteReplayPrediction` only to its requesting offline client. Live profiles and future/out-of-session inputs are rejected. Angular now labels the experimental release explicitly when 1m is selected, with distinct frozen SEL-R02-01 labels for 3m/5m.

## Actual SQL session replay

| Session | Feature rows | Successful target scores | Unavailable scores | Matured scored outcomes |
|---|---:|---:|---:|---:|
| 2026-12-15 | 375 | 2490 | 1260 | 2482 |
| 2026-12-16 | 375 | 2548 | 1202 | 2548 |
| 2026-12-24 | 375 | 2436 | 1314 | 2428 |

Across 1,125 chronological feature rows, eight unconditional targets each scored 886 times. Each of the two conditional recovery targets scored 193 times. All ten classifiers returned actual probabilities in every session. There were 2,390 INVALID_FEATURE_CLOCKS and 1,386 NO_QUALIFYING_PRECEDING_DECLINE target decisions. These validations were retained. Invalid/warm-up feature vectors are excluded from outcome construction. No missing feature or volume was synthesized.

Independent next-minute outcome evaluation uses observed completed future candles and existing percentage/ATR barriers. Incomplete terminal windows and gaps remain excluded. The 7,458 matured scored target rows have minute/event precision, recall, PR-AUC, Brier score, event confidence intervals, false alerts/session and bounded target-touch lead in [outcome-metrics.csv](../output/BEL_V3_OneMinute_E2E/outcome-metrics.csv). Three inspected sessions provide retrospective integration evidence, with no prospective qualification claim.

An independently requested 14:00 IST prefix on December 24 returned exactly the same probabilities, hashes, calibration and unavailable states as that frame in full-session chronological replay. Appending later history did not alter that earlier prediction.

## Browser and SignalR evidence

Actual browser checks switched between 1m/3m/5m horizons using the running .NET/Python stack. Screenshots and captured text confirm model version, actual raw/calibrated probabilities, calibration, observation and availability time, quality and NO_TRADE. The conditional recovery example displays NO_QUALIFYING_PRECEDING_DECLINE.

- [One-minute dashboard](../output/BEL_V3_OneMinute_E2E/dashboard-1m.png).
- [Frozen three-minute dashboard](../output/BEL_V3_OneMinute_E2E/dashboard-3m.png).
- [Frozen five-minute dashboard](../output/BEL_V3_OneMinute_E2E/dashboard-5m.png).
- [Unavailable recovery](../output/BEL_V3_OneMinute_E2E/dashboard-unavailable.png).

The actual SignalR negotiate/WebSocket/JSON handshake and ReplayBelMinute invocation returned BelMinuteReplayPrediction and successful completion. This verifies caller-only historical event transport. Historical Angular replay continues to use REST with no live subscription. Live SignalR/model observation for this experimental release remains disabled pending separate authorization.

Example at December 24 14:00 IST, direction percentage target: {"target": "direction_pct_1", "modelHash": "03ebd4900e6819ecbcf6e67f83322a28ab872790bb9b9855f42f8afdc1aee3c8", "horizonMinutes": 1, "modelVersion": "BEL-V3-1M-R01", "calibration": "raw", "status": "RESEARCH_ONLY", "reason": "NOT_QUALIFIED", "probabilities": {"DOWN": 0.13252851080345268, "SIDEWAYS": 0.7153445702271315, "UP": 0.1521269189694159}, "rawProbabilities": {"DOWN": 0.13252851080345268, "SIDEWAYS": 0.7153445702271315, "UP": 0.1521269189694159}}.
Actual warmed batch HTTP-side inference duration for that request: 490.9546000417322 ms. This excludes .NET SQL feature preparation. Browser timing during concurrent full-session replay is workload-dependent.

## Verification and limitations

- .NET Release builds passed with zero warnings/errors. Targeted V3 regression suite 6 passed, including live/future/non-session guards for the new replay service.
- Python targeted suites 15 passed, 1 skipped (existing isolated archive fixture). Existing TestClient deprecation warning remains.
- Angular 46 tests passed and production build passed.
- R02 manifest/source hashes, five frozen SEL models, new manifest and prospective protocol hashes verified. SQL remains 499,329 candles, 37 prediction rows, zero paper signals and six migrations. Protected historical SQL hash matches.
- Original model files, thresholds and prospective journals were preserved. No migrations, model training, threshold changes, orders or provider calls.

The retrospective replay output and computed outcomes remain in the isolated output directory. No retrospective row was counted toward the required 30 unseen sessions. No model is qualified. New live observation and live outcome journaling for BEL-V3-1M-R01 remain separately gated. Full-session replay is sequential and may take several minutes. Existing script output includes a Pandas warning when invalid variable-length feature vectors are padded for diagnostics; only validated complete vectors enter outcome calculations.

Changed `nifty/Controllers/BelMinuteResearchController.cs`, `nifty/Program.cs`, `nifty/Hubs/MarketHub.cs`, `backend/NiftyPrediction.Tests/BelV3ObservationTests.cs`, and Angular `bel-intelligence.component.html`. Reproducible validation scripts are in tmp/verify_minute_replay.py and tmp/verify_minute_browser.py. [Machine-readable summary](../output/BEL_V3_OneMinute_E2E/summary.json) and [integrity evidence](../output/BEL_V3_OneMinute_E2E/integrity.json) accompany the screenshots.
