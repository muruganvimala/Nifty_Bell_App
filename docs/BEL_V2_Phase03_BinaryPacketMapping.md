# BEL V2 Phase 3 · SmartAPI binary packet mapping

**Offline evidence only** · Public documentation reviewed 2026-12-26. No authenticated access, socket, token lookup or subscription attempt. The application resolves BEL-EQ at runtime via BelUniverse. Test token 123 is synthetic.

[Angel One WebSocket response and level layout](https://smartapi.angelone.in/docs/ResponseStructure) · [Subscription limits and scaling](https://smartapi.angelone.in/docs/Instruments) · [Official Python SDK implementation](https://github.com/angel-one/smartapi-python/blob/main/SmartApi/smartWebSocketV2.py) · [20-level retirement](https://smartapi.angelone.in/smartapi/forum/topic/5217/deprecation-of-20-market-depth-from-websocket-2-0-effective-april-25-2025).

## Transport

Action 1, mode 3 Snap Quote, NSE cash exchange type 1. The existing authenticated BEL socket sends a second token-mode request for BEL only, alongside the mode 2 Quote subscription. Mode 2 remains the only BEL candle and volume input. The separate NIFTY LTP mode 1 implementation is unchanged. No additional socket, order feed or mode 4. Documented budgets are three concurrent sockets per client code and 1,000 token-mode subscriptions per session. Count both BEL modes and all other applications. These ceilings do not guarantee account access or update frequency.

## Zero-based byte layout

SmartApiMarketDepthParser expects exactly 379 bytes, little endian. The parser reads from spans with BinaryPrimitives. Exchange timestamps identify feed time, not receipt or last trade time. Price conversion is specific to NSE cash.

| Start | Bytes | Wire data | Handling |
|---:|---:|---|---|
| 0 | 1 | Mode | Must be 3 |
| 1 | 1 | Exchange | Must be 1 |
| 2 | 25 | Numeric ASCII instrument ID | Compare to resolved BEL token, permit trailing spaces or NUL only |
| 27 | 8 | Signed sequence | Reject negative, zero treated as unavailable. No sequence assumptions for indexes |
| 35 | 8 | Unix milliseconds | UTC, valid session, not future, freshness checked |
| 43 | 8 | Last price in paise | Positive Int64 / 100m |
| 51 | 8 | Last traded quantity | Nonnegative Int64 |
| 59 | 8 | Average traded price | Not used |
| 67 | 8 | Session traded volume | Nonnegative Int64. Informational only |
| 75, 83 | 8 each | Provider total buy, sell quantities | Finite nonnegative integral Float64 within exact integer range, converted to decimal |
| 91, 99, 107, 115 | 8 each | Open, high, low, close | Not consumed. Quote prefix ends at 123 |
| 123 | 8 | Last trade timestamp | Not used as the book clock |
| 131, 139 | 8 each | OI and change | Not used for cash depth |
| 147 | 200 | Ten 20-byte records | Bid slots 1–5 followed by ask slots 1–5 |
| 347, 355, 363, 371 | 8 each | Circuit and 52-week limits | Outside this phase |

At record base 147 + 20i, i from 0 through 9, read the int16 flag at +0 (1 bid, 0 ask), int64 quantity at +2, int64 price at +10 and int16 order count at +18. Scale the price by 100. Missing slots retain their position and never shift the next price to a better rank.

The table for last price labels a 32-bit field but reserves eight bytes. The official SDK reads a signed 64-bit value. For sides, the SDK swaps internally named lists on output. Follow the final documented mapping and validate both flag and position. The SDK uses unsigned shorts for order counts while the table lists int16. The parser conservatively rejects signed-negative encodings. Verify any count above 32,767 against provider evidence before revising the rule. Both numeric conventions need a live reference check.

## Quality decisions

- VALID requires five levels per side, strict descending bids, ascending asks, unique positive prices and best bid below best ask. Quantities and order counts cannot be negative. Zero quantity at a positive price remains zero. An empty zero price/size/orders slot is omitted, producing PARTIAL. Missing top levels withhold BBO-dependent values. A complete zero denominator produces no imbalance classification.
- INVALID covers malformed length, token, value, ordering, side, locked or crossed book and future exchange time. Non-mode-3 messages are handled by the existing feed routing. Unsupported modes fail standalone parsing.
- DUPLICATE or OUT_OF_ORDER frames are counted and discarded without refreshing the previous good snapshot. Sequence jumps and inter-update gaps break rolling continuity. A sequence jump is diagnostic evidence, not proof of an exchange loss. Confirm whether sequence numbering is contiguous for a single token. With no sequence, same-millisecond observations are conservatively deduplicated.
- STALE covers excessive feed-to-receipt delay, queue lag and age on read. MARKET_CLOSED covers non-trading dates and frames outside 09:15 inclusive through 15:30 exclusive IST. UNAVAILABLE covers missing input or disabled/disconnected state. There is no fabricated fallback book.
- Snapshots describe displayed liquidity. They do not contain trader identity, aggressor attribution, individual cancellation records or historical order replay. Account permissions and actual delivery remain [pending validation](BEL_V2_Phase03_LiveValidation.md).
