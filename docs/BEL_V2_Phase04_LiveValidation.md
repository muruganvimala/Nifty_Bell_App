# BEL V2 Phase 4 · Live validation pending

2026-12-27 IST · No live access attempted. Phase 3 also remains pending. No deployment or trading decision follows from these offline results.

1. Complete the [Phase 3 checklist](BEL_V2_Phase03_LiveValidation.md) with explicit authority. Confirm account entitlement, same-socket subscriptions, token, packet mapping, sequence scope, exchange clock, side ordering and measured-volume parity. If per-token sequences are discontinuous, record reset counts and withhold classification until semantics are understood.
2. In an authorized isolated session verify the first full book yields only a baseline. Independently reconcile adjacent complete Mode 3 pairs against the [formulas](BEL_V2_Phase04_Formulas.md), including simultaneous changes and price transitions across ranks. Confirm boundary losses have no cancellation interpretation.
3. Check arrival delay, tied timestamps, sequence gaps, partial frames, stale intervals, overload, reconnects, close and next-session transitions. Verify no comparison spans a break. Confirm diagnostic resets, warm-up and stale suppression in both API and UI events.
4. Measure actual rates, queue drops, GC, processor latency, endpoint age and memory over complete sessions. Check counts and lag during bursts and compare Mode 2 candles and volume against a reference. Verify no signed trade-volume attribution from cumulative counters.
5. Reconcile six rolling windows with an independent causal calculation. Verify signal publication only at the authorized throttle, status clearing and reconnect refresh. No prediction, journal or order routing from OFI.
6. Stop the supervised test, restore disabled settings and record session date, coverage, mismatches, limits and sanitized evidence. Do not collect or archive raw data without appropriate rights.

No Phase 5 work is authorized by this checklist.
