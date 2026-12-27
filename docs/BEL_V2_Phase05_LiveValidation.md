# BEL V2 Phase 5 · LIVE_VALIDATION_PENDING

No authenticated provider request or live collection was performed. No predictive accuracy was measured.

1. Obtain separate authorization and verify account rights. Complete [Phase 3 checks](BEL_V2_Phase03_LiveValidation.md) and [Phase 4 checks](BEL_V2_Phase04_LiveValidation.md). Confirm sequence scope, actual mode delivery, price units, side flags, timestamps, gaps and measured-volume parity.
2. In an isolated supervised session reconcile exchange, receipt and availability clocks. Confirm OBI and OFI match one book and no comparison spans session, sequence or subscription boundaries.
3. Independently calculate visible and matched drops, boundary exits, refill legs, pressure duration, spread baselines and frozen quote levels. Record counterexamples, including ordinary rank changes, overlapping refill legs and counter corrections. Never label individual cancellations or aggressors from this feed.
4. Test opening warm-up, valid midday windows, close, staleness, reconnect and overload. Check occupied seconds, retention, dropped writes, GC pauses, event ID stability, cooldown, bounded history and throttle delivery. Assess Phase 3 and Phase 4 raw retention independently.
5. Reconcile REST and MarketHub against observed events. Verify no journal entries or model decisions caused by liquidity. Stop and restore disabled settings. Record real dates and limits without credentials. Raw archival remains pending separate rights and implementation.
6. Keep all classifications research-only. Evaluate predeclared labels and unseen sessions separately before making any predictive claim. Phase 6 remains pending.
