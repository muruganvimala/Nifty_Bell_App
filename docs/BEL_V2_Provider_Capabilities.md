# BEL V2 · SmartAPI provider capabilities

Reviewed 2026-12-26. Public documentation only. No account, authentication, instrument download, paid-data test, market socket or orders. **No account entitlement was verified.** Earlier successful historical collection and stored candles do not establish present permissions, packet quality, derivative access or rights to retain or redistribute data.

## Capability matrix

| Requirement | Public evidence | Current application and decision |
|---|---|---|
| Five-level depth | [WebSocket 2.0 packet layout](https://smartapi.angelone.in/docs) specifies Snap Quote and ten book entries. [FULL REST quote](https://smartapi.angelone.in/docs/ResponseStructure) includes the five leading levels on each side. | Documented. BEL mode 2 does not decode them. Validate mode 3 equity frames before enabling features. |
| 20 levels | [Angel One deprecation notice](https://smartapi.angelone.in/smartapi/forum/topic/5217/deprecation-of-20-market-depth-from-websocket-2-0-effective-april-25-2025) retired this feed effective 2025-04-25. | Exclude legacy depth mode 4 from design, even if an SDK still exposes it. |
| Best prices and quantities | [Best Five fields](https://smartapi.angelone.in/docs/Instruments) carry side, quantity, price and order count. | Select the highest valid bid and lowest valid ask using verified side flags and instrument scaling. Total buy and sell quantities are different fields. Reject crossed, empty, stale and malformed snapshots. |
| Historical depth | The [historical interface](https://smartapi.angelone.in/docs/MarketData) describes candles and separate OI history. No historical book replay endpoint was established. | Treat as unavailable for planning. Only use authorized captured or licensed snapshots. OHLCV cannot reconstruct queues. |
| Futures OI | [Snap Quote and FULL quote](https://smartapi.angelone.in/docs) expose OI. [Historical OI](https://smartapi.angelone.in/docs/Exceptions) uses getOIData for active F&O contracts. | NFO and BEL contract coverage unverified. The documented OI percentage-change field is unreliable. Calculate changes from validated absolute observations on the same contract. Do not assume expired-contract history. |
| Options chain | [Greeks service](https://smartapi.angelone.in/docs/ResponseStructure) returns strike-level Greeks and IV for an underlying and expiry. [Provider response on chains](https://smartapi.angelone.in/smartapi/forum/topic/4364/option-chain-live-data) describes separate option data rather than a native chain. | No current complete chain endpoint established. Any derived surface needs dated master, CE/PE strike tokens, quotes, OI and as-of joins. Validate available expiries and missing strikes. Never backfill earlier decisions with later chain states. |
| Aggressor and queue events | The [socket contract](https://smartapi.angelone.in/docs/Instruments) describes aggregated quotes. No order-by-order identifiers, definitive trade direction, cancellation stream or complete exchange event log established. | Only snapshot-based proxies are defensible. A depleted level could reflect a trade, cancellation, repricing or dropped frame. No participant attribution. |

## Transport and limits

[WebSocket contract and quotas](https://smartapi.angelone.in/docs/Instruments) describe modes 1 LTP, 2 Quote and 3 Snap Quote. The [binary layout](https://smartapi.angelone.in/docs) describes 51, 123 and 379 bytes respectively. For mode 3 check absolute OI at byte 131 and ten 20-byte book records beginning at 147 against captured fixtures. Validate the full frame before decoding. Continue heartbeats and detect feed stalls independently of a connected socket.

- Up to three concurrent sockets per client code and 1,000 subscriptions per socket are documented. Budget by token and mode. The same instrument across three modes costs three subscriptions. Identical subscriptions do not add capacity. Allow for other apps and reconnect overlap. The existing NIFTY and BEL collectors can occupy two connections. Prefer replacing the BEL equity mode within an isolated V2 trial over adding redundant subscriptions.
- [Quote documentation](https://smartapi.angelone.in/docs/ResponseStructure) describes batches up to 50 symbols at one request per second. The [general table](https://smartapi.angelone.in/docs) also shows 10/s, 500/min, 5,000/hour for quote. Plan at most one batch per second and respect longer windows. REST is for checks and snapshots, not lossless event recovery.
- Published candle limits vary across official indexed pages. [MarketData](https://smartapi.angelone.in/docs/MarketData) shows 2/s, 40/min, 2,000/hour, [Exceptions](https://smartapi.angelone.in/docs/Exceptions) shows 3/120/5,000 and [Instruments](https://smartapi.angelone.in/docs/Instruments) shows 3/180/5,000. These are conflicting documentation snapshots, not three account tiers. Keep the existing local 2/40/2,000 ceilings pending confirmation against the [rate page](https://smartapi.angelone.in/docs/RateLimit) and provider support. Share budgets across processes and back off on throttling.
- [Historical window table](https://smartapi.angelone.in/docs/MarketData) gives 30 days for one-minute and 100 days for five-minute candles. The current client uses these limits. Range acceptance does not imply every row was returned. Check expected slots after every request.
- [Published rate table](https://smartapi.angelone.in/docs) indicates one request per second for optionGreek. A distinct reliable getOIData quota and a guaranteed socket update frequency were not established. Obtain confirmation before sizing subscriptions or bulk collection. Do not infer them from the candle quota.

## Entitlement checklist for a later authorized session

1. Confirm permitted segments, market-data retention, intended research use, client-wide socket capacity and effective endpoint quotas with provider support. Keep evidence redacted.
2. On a separate approved read-only trial verify an active BEL equity token, one active future and matched option strikes. Record timestamp skew, mode, packet length, sequence behavior, quote freshness, price scale, lot units and errors. Never store auth headers or tokens in the report.
3. Reconcile best prices and OI against independent same-time displays within predeclared tolerances. Exercise reconnect and missing-frame invalidation. Document absent fields and zero-versus-null semantics.
4. Until verified, use unavailable states, exclude unsupported inputs and preserve NO_TRADE. A successful login or a single populated frame is insufficient evidence of continuous entitlement.

[Architecture audit](BEL_V2_Architecture_Audit.md) · [Progress](BEL_V2_Implementation_Progress.md)
