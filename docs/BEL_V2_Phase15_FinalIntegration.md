# BEL V2 Phase 15 · Final integration

28 December 2026 IST · **RESEARCH_ONLY · NO_TRADE**

| Classification | Evidence |
|---|---|
| OFFLINE_VERIFIED | Six-service Historical and Replay integration, SQL, CAL01, browser, local SignalR, synthetic Parquet and journal checks |
| LIVE_VALIDATION_PENDING | No authenticated request, live collector, broker subscription, task registration or order |
| DATA_COLLECTION_REQUIRED | 0 of at least 30 unseen complete sessions obtained during this phase |
| MODEL_QUALIFICATION_PENDING | No model qualified. Both minute and event support are required. No 70–90% reliability claim |
| NO_TRADE | Frozen diagnostic thresholds only. Missing prerequisites abstain. No automatic promotion |

## What changed

- The Phase 6A launcher, common ownership helpers, check command and ObservationMonitor now include loopback port 8193, CAL01 inventory, release and activation checks. The project virtual environment received the two missing Phase 12 packages pinned in `requirements-bel-v2.txt`. Historical remains the default.
- ObservationProfile, ObservationSignals, Program and BelDecisionWorker gate the prospective pipeline on the dated live profile, persistence, depth and archive approval. The worker freezes 11 class/target keys, reuses one ordered prefix, drains its bounded queue and exposes drops, backlog, unavailable decisions and server publication time. Browser receipt delay is separate. Additional warning and movement updates and trap decision timestamps use the existing MarketFeed.
- `Invoke-BelObservationDay.ps1` is the one-date wrapper for scheduled or supervised starts. It records persistent health checkpoints and calls `src.bel_v2.prospective` only after orderly close and daily integrity checks. No task was registered. Plan-only conversion of 08:55 and 15:32 IST to 03:25 and 10:02 UTC passed. A missing authorization failed closed. An isolated scheduler rehearsal created the trigger and action objects with a limited account, a 03:25 UTC start and an eight-hour execution limit. Registration and archive access were stubbed. Full unattended operation remains unverified.
- Phase 15 supersedes the earlier three-sidecar startup instructions and two-minute pre-open connection allowance. No schema, prediction threshold or production model changed.

## Final verification

| Check | Actual result |
|---|---|
| .NET Release | 0 warnings and errors. 303/303 tests passed, including authorized isolated journal rehearsal, read-only production repository tests, clock gates, duplicate suppression, synthetic report, recovery and drain faults |
| Python | 478 passed, 163 subtests passed, no skips after supplying all eight .NET archive fixtures. One pandas date inference deprecation warning in the existing direction label helper |
| Angular | 37/37 tests in nine files. Production build succeeded. Lazy intelligence chunk 58.56 kB raw |
| Contract | 74 paths under /api/bel/v2 in /swagger/bel-v2/swagger.json. No new API route required |
| Launcher | 8000, 8188, 8190, 8193, 5193 and 4200 all healthy and owned in both profiles. Replay shutdown stopped all six, released listeners and removed ownership state |
| Paper journal | Read endpoints signals, performance and coverage returned 200 and signals/latest returned 204. The separate restored Phase 2B copy contained ten rehearsal records. No fixture entered the production journal |
| Browser | [Historical health](screenshots/phase15/health.png) and [Replay](screenshots/phase15/replay.png). SQL-backed 24 December 14:57 IST bull-trap confirmation disappeared when rewound to 14:56 risk. Replay reads stayed isolated. No page errors |
| SignalR | Chrome observed HTTP 101, both SubscribeBel and SubscribeNifty calls and connected status. Closing the local hub socket caused a second 101 and restoration of both subscriptions. This tests the application hub only |
| SQL and artifacts | 82,228 candles, 12 predictions, 0 paper signals, 6 migrations. Ordered source frame matched the R01 snapshot. 38,050 feature rows, 4,299 fold models, 4,974 WF01R members, 71 CAL01 plans and 138 distinct referenced model files verified. Zero differences across 367 legacy data/model digests. No migration |

### Timings and failure behavior

Chrome through the Angular proxy to .NET, SQL and CAL01 on historical 24 December 2026 inputs. One request per row. Every available result returned HTTP 200 and NO_TRADE. These are research probabilities, not accuracy.

| UTC | Target | Calibrated | Round trip ms |
|---|---|---:|---:|
| 07:02 | Base 5m | 0.647011 | 281 |
| 07:16 | ATR expansion 5m | 0.497107 | 266 |
| 07:16 | Fall excursion 5m | 0.030103 | 265 |
| 07:11 | Direction SIDEWAYS 15m | 0.309377 | 328 |
| 03:50 | Base warm-up | UNAVAILABLE, null | 110 |

Direct CAL01 scoring on pinned rows, excluding imports and transport, took 194.82 ms on the first base call and 144.30 ms on the first expansion call. Ten warm calls each had median 89.09 and 84.24 ms respectively. An offline Historical API sample reported 0.43% CPU and 125,435,904 bytes working set.

The existing .NET suite's accelerated 301-second synthetic trace at 1,000 packets per simulated second wrote 301,002 envelopes across 262 files with zero loss, failures or pending items. Queue peak 60%, write p95 1,249 ms, wall 177.63 s, process CPU 191.34 s and peak RSS 812.8 MiB. The derivative fixture processed 1,867.8 packets/s. These are test-host observations under concurrent work, not capacity guarantees. Real exchange-to-browser latency, production drops and full-day memory stability are unknown.

## Still gated

Only the configuration-only path was exercised for LiveObservation. It reserved 30 slots with all options and started no host. Clock sync was recent. D had 208.8 GiB free but the archive directory was absent. SQL negotiated legacy TLS 1.0. Review protocol support. Calendar configuration covers 2026 only. Resolve these operational issues and confirm account permissions, retention rights and external subscription use before observation.

Validate genuine feed timestamps, measured BEL volume, index volume absence, SQL continuity, five-level depth, OFI/OBI, absorption, derivatives and missing IV, denied feeds, broker reconnect and automatic delivery during an authorized session. No live performance or profitability conclusion follows from offline validation.

[User guide](BEL_V2_UserGuide.md) · [Dated observation and shutdown](BEL_V2_LiveObservation_Runbook.md) · [Prospective protocol](BEL_V2_ProspectiveValidation.md)
