# BEL V2 Phase 3 · Five-level order book

**OFFLINE_VERIFIED · LIVE_VALIDATION_PENDING**. Disabled by default. No broker session, live market data, ML inference, retraining or schema operation. Imbalance describes visible resting size. No probability, trading instruction or participant attribution is inferred.

[Packet mapping](BEL_V2_Phase03_BinaryPacketMapping.md) · [Storage](BEL_V2_Phase03_StorageDesign.md) · [Live checklist](BEL_V2_Phase03_LiveValidation.md) · [Progress](BEL_V2_Implementation_Progress.md)

## Existing implementation and changes

SmartApiAuthenticationService already provides cached and refreshed sessions. SmartApiInstrumentResolver is NIFTY-only. BelUniverse resolves BEL-EQ at runtime and rejects ambiguous NSE master entries. BelLiveCollector already owns the scheduled socket, reconnect loop, ping, market processors and persistence queue. Reuse all of them. Each reconnect resolves the master and resends subscriptions. A correlated depth rejection disconnects the depth state while allowing Quote collection to continue. A socket interruption resets the book. When depth is enabled, 30 seconds of no socket frames triggers reconnect. Pongs alone do not guarantee depth freshness.

SmartApiBinaryTickParser retains mode 1. BelQuoteDecoder retains mode 2 and calculates cumulative volume differences. Only that decoder supplies BEL MarketTick and MarketTickProcessor. Mode 3 goes to an independent queue. BelEarlyWarningService remains candle-based and OrderBookAvailable remains false there. BelPaperJournal and NO_TRADE are unchanged. No Angular or model integration in Phase 3.

```mermaid
flowchart LR
  A[Existing SmartAPI session and BEL master] --> W[BelLiveCollector shared socket]
  W -->|Quote 2| Q[BelQuoteDecoder]
  Q --> C[Existing ticks, bars and SQL]
  W -->|Snap Quote 3| B[Bounded nonblocking frame channel]
  B --> P[Single-reader parser and quality checks]
  P --> D[Latest BEL book and imbalance]
  D --> R[Bounded receipt-time observations]
  R --> API[Read-only API and Swagger]
  D --> API
  D --> S[Optional throttled MarketHub publisher]
  P -. future archive contract .-> F[Parquet design only]
```

Each frame carries a connection epoch and loss counter. Old queued frames cannot repopulate a reconnected book. TryWrite never waits for SQL, HTTP, ML or SignalR. A full queue increments dropped and invalidates continuity. The next accepted update starts a fresh window. Processing is serialized per BEL stream. Reads use a short synchronization boundary shared with the depth worker. Computing windows scans retained observations once per horizon on demand, O(windows × retained points), not per incoming packet. The status and SignalR paths skip that scan. Poll sensibly and profile lock duration under real rates.

## Configuration

nifty/appsettings.Development.json under BelV2:MarketDepth. Startup validates bounds, threshold order, unique positive horizons, capacity and exactly five positive weights. The previously configured Bel:PaperTradingEnabled remains true. Bel:LiveEnabled and SmartApi:HostedCollectorEnabled remain false. The depth option alone does not start a socket. Without the shared BEL feed an enabled service remains disconnected or market closed.

```json
{
  "BelV2": {
    "MarketDepth": {
      "Enabled": false, "Levels": 5, "StaleAfterMilliseconds": 3000,
      "ChannelCapacity": 10000, "MaxObservations": 30000,
      "EnableRawArchive": false, "EnableSignalR": false,
      "PublishIntervalMilliseconds": 1000,
      "BuyThreshold": 0.25, "StrongBuyThreshold": 0.60,
      "SellThreshold": -0.25, "StrongSellThreshold": -0.60,
      "RollingWindowsSeconds": [5, 15, 30, 60, 180, 300],
      "Weights": [1, 0.8, 0.6, 0.4, 0.2]
    }
  }
}
```

## Quantitative contract

Let b and a be best bid and ask prices, B_i and A_i the displayed sizes at rank i. B(k) and A(k) are sums of the first k contiguous sizes. Empty sides and undefined quotients return null.

| Field | Definition |
|---|---|
| Best bid and ask | Prices at explicit rank 1. Strictly ordered and uncrossed. |
| Spread, mid, spread percent | a − b, (a + b)/2, 100 × spread / mid |
| Visible sizes and ratio | Sum observed quantities on each side. Visible bid sum divided by visible ask sum. Partial sums represent only reported levels. |
| OBI1, OBI3, OBI5 | (B(k) − A(k)) / (B(k) + A(k)) for k = 1, 3, 5. Any absent required rank makes the corresponding measure unavailable. |
| Weighted imbalance | Sum of w_i × (B_i − A_i) divided by sum of w_i × (B_i + A_i), all five levels required |
| Microprice | (a × B_1 + b × A_1) / (B_1 + A_1). Deviation equals microprice minus mid. |
| Concentration | Best quantity divided by that side's observed total, separately per side |
| Largest visible levels | Maximum displayed quantity with its price, rank and order count. First rank wins a tie. |
| Provider total imbalance | Same normalized difference using only provider total buy and sell quantities. It is independent of visible depth. |

Normalized values are bounded by −1 and +1 for nonnegative sizes. Full, fresh OBI5 alone determines the **unvalidated research classification**. Values at least 0.60 are STRONG_BUY_IMBALANCE, from 0.25 up to 0.60 are BUY_IMBALANCE, at most −0.60 are STRONG_SELL_IMBALANCE, above −0.60 through −0.25 are SELL_IMBALANCE. Interior values are NEUTRAL. Missing depth or undefined OBI5 is INSUFFICIENT_DATA. Stale or unusable reads return STALE or UNAVAILABLE and suppress the book and result. No strategy consumes these labels.

## Windows

Receipt times determine what could have been observed. For each requested duration W use valid observations from now − W through now, inclusive, excluding later timestamps. The immediately preceding hold may contribute to time coverage, never to sample count. The last observed OBI5 is held only to the next receipt, freshness expiry or cutoff, whichever comes first. Time-weighted mean is sum of value × covered duration divided by total covered duration. No duration means null. Coverage is covered duration / W. Frequency is sample count / W in updates per second.

Report current, arithmetic mean, minimum, maximum, population standard deviation and least-squares slope of imbalance against elapsed seconds. First-to-last differences cover OBI5, bid size, ask size, spread expansion and both concentration shares. Average spread is the arithmetic mean. Change requires two samples and slope also needs distinct times. No interpolation across losses, stale gaps, invalid books, partial depth, reconnects or sessions. No calculation uses future candles. See [quality decisions](BEL_V2_Phase03_BinaryPacketMapping.md).

## REST and notifications

Development Swagger UI at /swagger/index.html, OpenAPI at /swagger/bel-v2/swagger.json. GET /api/bel/v2/order-book is the base. Every depth route below returned HTTP 200 on a temporary loopback API with all market collection disabled.

| Suffix | Contract |
|---|---|
| Base | BelDepthView containing status, snapshot, imbalance, statistics |
| /latest | Same latest view, statistics omitted as an empty array |
| /imbalance | Same latest view including the input book, without rolling scan |
| /statistics | Full latest view with configured rolling windows when usable |
| /status | BelDepthStatus directly, including freshness, errors, losses, reconnects, quality counts and researchOnly |

Actual disabled base response, reformatted:

```json
{
  "status": {
    "symbol": "BEL", "collectorStatus": "DISABLED", "dataQuality": "UNAVAILABLE",
    "classification": "UNAVAILABLE", "dataAgeMilliseconds": null, "arrivalDelayMilliseconds": null,
    "accepted": 0, "dropped": 0, "gaps": 0, "reconnects": 0, "processingErrors": 0,
    "lastPacketQuality": "UNAVAILABLE",
    "packetCounts": {"UNAVAILABLE":0,"VALID":0,"PARTIAL":0,"STALE":0,"DUPLICATE":0,"OUT_OF_ORDER":0,"INVALID":0,"MARKET_CLOSED":0},
    "windowEvictions": 0, "researchOnly": true
  },
  "snapshot": null, "imbalance": null, "statistics": []
}
```

Data age is read time minus the last accepted exchange timestamp. Arrival delay is receipt minus exchange time, so it also includes clock error. Last packet quality is distinct from current book usability. Duplicate and reordered inputs cannot refresh the clock.

MarketHub at /hubs/market reuses SubscribeBel and market:BEL. BelDepthUpdated carries the snapshot. BelOrderBookImbalanceUpdated carries symbol, exchange and receipt times, sequence, quality, imbalance and researchOnly. BelDepthStatusChanged reports changes in state, quality, loss, gaps or errors. Publication is disabled. When separately enabled, a timer samples the newest book at the configured interval and skips unchanged books. Consumers should clear stale data and refresh via REST after reconnect. No automatic orders.

## Offline evidence

- dotnet restore NseMcpApi.slnx completed with package audit disabled. Release build had zero errors and warnings. Full dotnet test passed 166/166 with zero skipped, including 38 new synthetic cases, the prior NIFTY, BEL and journal suite, read-only main SQL probes and the already populated ten-row isolated rehearsal verification. No fixture seeding needed.
- Tests cover binary boundaries, side, order counts, scaling, malformed and truncated packets, partial and zero books, spread, microprice, concentration, all OBI variants, thresholds, gaps, rolling expiry, clipped holds, future exclusion, session edges, reconnect state, bounded loss, disabled API responses, sampled hub events and mode isolation. Socket transport and provider acceptance remain unverified.
- Swagger JSON and UI returned 200. Latest NIFTY five-minute and BEL one-minute candles and both prediction history routes returned 200. Paper signals, performance and coverage returned 200, latest returned 204 on the empty journal, invalid take returned 400. Temporary API stopped. No prediction POST, broker traffic or live data.
- EF snapshot matched. Main counts unchanged at 82,228 candles, 12 predictions, zero journal rows and six migration records. No new migration. SHA-256 for all five serving artifacts matched the [baseline](BEL_V2_Architecture_Audit.md) before and after.
- New domain MarketDepth.cs, application MarketDepth.cs and MarketDepthRollingWindow.cs, infrastructure SmartApiMarketDepthParser.cs and BelMarketDepthService.cs, API BelDepthController.cs and BelDepthPublisher.cs, tests BelDepthTests.cs. Updated BelLiveCollector.cs, SmartApiWebSocketConnection.cs, Program.cs, NseMcpApi.csproj and appsettings.Development.json. No Python, Angular, model or dataset changes.
