# BEL V2 Phase 3 · Live validation checklist

2026-12-27 IST · **OFFLINE_VERIFIED / LIVE_VALIDATION_PENDING**. No actual market packet received in this work. This checklist is for a separately authorized supervised session. It does not start a collector. Phase 4 remains pending.

## Before any connection

- [ ] Confirm market-data-only scope, permitted segments, depth entitlement, quote limits, retention rights and session schedule. The public [SmartAPI specification](https://smartapi.angelone.in/docs/Instruments) is capability evidence only. Budget distinct subscriptions for Quote and Snap Quote, and include other applications in the client-wide socket count.
- [ ] Reconfirm that the resolved token belongs to BEL-EQ on NSE for that date. Verify exchange clock offset. Never include authentication headers, tokens, user configuration or TOTP in evidence.
- [ ] Verify the deployment flags and side effects of the existing shared collector. The hosted switch also controls scheduled NIFTY predictions. Obtain separate approval for any live services and persistence. Keep raw archive and hub publication off until individually reviewed. Do not change thresholds or permit orders.

## Supervised checks

- [ ] Observe a successful mode 2 and mode 3 subscription on the same socket. Verify 379-byte mode 3 frames. Compare multiple five-level snapshots against authorized contemporaneous reference quotes around the open, midday and close. Check paise scaling, quantity and order-count ranges, side flags, best prices, spread and circuit behavior.
- [ ] Confirm the actual sequence scope, repeated numbers, rollover, same-millisecond bursts, padded empty records and how provider totals are represented. Investigate every mismatch before relaxing validation. Do not infer market activity from an unavailable field.
- [ ] Recompute OBI1/3/5, weighted OBI, microprice, concentration and provider totals independently. Check coverage and time weighting over each window. Record receive lag percentiles, processing lag, queue drops, gaps, clock skew, peak rate, GC and memory. No throughput claim follows from the synthetic suite.
- [ ] Verify that each Quote increment reaches candles once. Compare one-minute measured volumes, finalized five-minute rollups and continuity before and after simultaneous mode 3 delivery. Confirm the existing warning model, paper gate and NO_TRADE behavior are unchanged.
- [ ] Observe stale suppression on a quiet or interrupted feed. Verify disconnect reset, restored subscriptions, clock and session resets and credential-safe error handling. If only mode 3 stops while other traffic continues, expect stale/unavailable until new depth or a supervised reconnect. A depth-only subscription rejection is isolated from Quote when the correlation ID is present.
- [ ] Check all five REST routes against the same timestamps. Under separate approval check throttled hub events, correct BEL group delivery, reconnect refresh and no valid book after close.
- [ ] Stop the supervised process and restore disabled flags. Record date, scope, counts, verified feed semantics, rejected examples and unresolved issues without secrets. Keep the journal and original models isolated.

## Acceptance decision

Do not mark live verification complete until actual authorized packets, reference reconciliation, candle regressions and recovery evidence are recorded. If access fails, leave the feed unavailable. Snapshot pressure alone is not signed trade flow and cannot establish manipulation or participant identity. Do not implement Phase 4 as part of validation.
