# BEL V2 Phase 14 · Angular market intelligence

28 December 2026 · OFFLINE_VERIFIED · LIVE_VALIDATION_PENDING · RESEARCH_ONLY · NO_TRADE

Open **BEL Intelligence** at `/bel-intelligence` from the existing dashboard. Use the Phase 6A Historical profile with the API on 5193 and Angular proxy on 4200. The launcher does not start CAL01. For research scores run the [Phase 13 loopback sidecar](BEL_V2_Phase13_Qualification.md) from the ML environment on 8193. No provider credentials are needed for replay.

## How to read the view

- Select the IST date, decision minute and chart interval. The last bar starts before the cursor and must have closed by it. Zoom, pan and hover for OHLC and measured volume. VWAP, EMA 9/20 and support/resistance follow the chart interval. Triangles show warnings or setups and diamonds show confirmations. Select a family or jump to a transition on the tape.
- The feature snapshot and model use their original minute inputs and completed five-minute context. The target selector includes direction classes, volatility, movement, recovery, base and trap targets. The diagnostic cut does not authorize a trade.
- Historical and simulated replay accept only SQL_CLOSE_PROXY rows. Close time is a proxy for availability because historical candles lack receipt timestamps. Live requires LIVE_OBSERVATION. The view checks schema, session, observation, availability, calculation, decision time and source clocks. Late, future, duplicate or stale inputs cannot supply a current score. Missing observations remain unavailable.
- System health is current even during replay. Model review is fixed retrospective evidence across previously inspected sessions. Neither feeds the as-of decision. No prospective outcomes are shown.

## Integration

Changes are under `NiftyLightGBM_App/app/frontend`. The lazy route and navigation use `app.routes.ts`, `app.component.ts` and the existing shell. `bel-intelligence.component.*` and `bel-intelligence.ts` manage the session, analysis tabs, clocks and API requests. `bel-session-chart.component.ts` renders the interactive SVG. `bel-evidence.component.ts` isolates performance. `market-feed.service.ts` reuses the market hub, reconnect and subscriptions. Other shell changes are in `src/index.html` and `angular.json`.

| Source under /api/bel/v2 unless specified | Use |
|---|---|
| /api/market/candles/latest and /api/market/candles | Session discovery and completed chart bars |
| features/schema and features with session=true | Market context, regime, fall/rise, recovery, base, breaches and traps. Also OBI, OFI, liquidity, absorption, replenishment, basis, OI, positioning, PCR and IV when recorded |
| POST predict | Raw and calibrated probabilities, horizon, model identity and abstention. Historical requests send asOfUtc. No order actions |
| performance, calibration and model-status | Historical minute and event estimates, confidence intervals, coverage, false alerts, timing and qualification |
| order-book/latest, derivatives/options-chain and derivatives/coverage | Live-only five levels, option quotes and Greeks, subscribed versus expected legs. Account-wide quota is unavailable |
| system/status and model-status | SQL, Python, authentication, collectors, archive, queues, drops, gaps and planned subscriptions |

The API count stays at 74. Aggregate PR-AUC and reliability buckets come from `src/research/bel-cal01.json` only for a matching release. Rebuild with `python -m app.frontend.tools.export_cal01` from the ML root. The exporter verifies the release and uses saved fold 3 predictions. It exports no individual labels.

OnPush and signals isolate updates. Superseded reads are cancelled. Seeking waits 120 ms and chart interval changes reuse a current score. Only Live connects the intelligence page to SignalR. Duplicate identifiers are bounded and invalidations are grouped over 450 ms before REST refresh. Live includes periodic fallback reads and source age checks. System polling runs separately every 20 seconds. No activation flags changed.

## Chrome checks with SQL and CAL01

24 December 2026, IST. The historical page showed [75 five-minute bars](screenshots/phase14/session.png) and replay returned 375 one-minute bars at the close. Close ₹411.40. The ATR expansion five-minute research score at 15:30 was 35.4% raw and 41.4% calibrated. The decision stayed NO_TRADE.

| Time | Observed transition |
|---|---|
| 13:37 / 13:39 | Strong fall warning then [fall confirmation](screenshots/phase14/264.png) |
| 14:21 / 14:35 | Selling exhaustion then early recovery |
| 14:44 / 14:45 / 14:50 | Rise confirmed, [recovery confirmed](screenshots/phase14/330.png), then base confirmed |
| 14:56 / 14:57 | ATR bull-trap risk then [confirmation](screenshots/phase14/342.png). Rewinding to 14:56 removed the later confirmation |

[Model review](screenshots/phase14/review.png) showed base formation over 22 sessions, 25 November–24 December. Minute precision was 70.1% (95% CI 66.8–73.6%), recall 78.9%, coverage 68.9%, PR-AUC 0.741. Distinct-event precision was **35.3%** (31.7–39.8%), recall 85.7% (72/84), with 6 false alerts per session. Median five minutes to target can reflect label maturity. It is not established advance warning or trading accuracy.

[Mobile](screenshots/phase14/mobile.png) fit a 390 px viewport. Zoom and crosshair worked. Historical order flow and derivatives showed unavailable without requests to live detail endpoints. No browser console or page errors were observed. Navigation returned to the existing market overview. [System](screenshots/phase14/system.png) showed SQL healthy, CAL01 available, other Python services unavailable, collector stopped and archive disabled. The overall degraded status was expected in this isolated run.

## Verification and remaining limits

`npm test` passed 37/37 tests in nine files including five new cases in `bel-intelligence.spec.ts`. Integration testing exposed a mode-switch clock lag. The fix synchronizes time on entering Live and the test verifies subscription freshness and expiry. `npm run build` passed in production mode with 341.53 kB initial and 58.07 kB lazy intelligence chunk. No backend changes, so the .NET suite was not rerun.

Read-only SQL checks matched the pinned R01 source frame and unchanged counts of 82,228 candles, 12 predictions, zero BEL paper signals and six migrations. R01 had 38,050 rows. The integrity audit verified 4,974 WF01R manifest entries, 71 CAL01 plans and model/peer hashes. The 367 legacy file digests had zero differences. CAL01 manifest SHA-256 was `4abae9b5fb33cbe5de31e5288691bfd9f3c425c522deda11009dc266e192de2e`.

Local verification services stopped. No database writes, migrations, training, activation, broker requests or orders. Phase 15 remains pending. Authorized prospective verification is still needed for live freshness, SignalR disconnect/reconnect under load, actual book and derivatives entitlements, subscription usage and queue saturation. No model qualified.
