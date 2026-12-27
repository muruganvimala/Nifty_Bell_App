# BEL 5A · Archive schema 1

Every part is flat Parquet. The durable identity is CaptureMode + Symbol + TradingDate + SessionId + ContinuitySegmentId + SnapshotId. Join on the actual identifiers, never just the millisecond. Event transitions also use EventId and EventState. SessionId is a process writer GUID scoped by day. Part order comes from the manifest, not lexical names. The feature contract is BEL-MICRO-1. Raw depth has a null FeatureVersion.

- *Utc fields are signed INT64 counts of 100 ns since 1970-01-01T00:00:00Z. In Python convert ticks × 100 to UTC nanoseconds. TimestampUtc is the exchange instant on measurements. For administrative diagnostics it denotes the observation clock. ReceivedTimestampUtc is the local receipt. AvailableAtUtc is the earliest archive decision boundary sampled after evaluation. The three clocks need not coincide.
- TradingDate is yyyy-MM-dd in Asia/Kolkata. SequenceNumber is nullable int64. IsSynthetic is boolean. Quantity and raw price columns are integer values. Raw LastTradedPrice and BidPrice1…5 / AskPrice1…5 are **paise**, divide by 100 for INR. Orders are nullable int32. Empty levels stay null at the corresponding rank.
- Derived C# decimal values are exact invariant UTF-8 G29 decimal strings, including possible exponent notation. Use decimal.Decimal in Python. This preserves full precision even when microprice has an unknown scale. Derived prices are in INR. Native double measurements including coverage, rates and standardized values remain floating point. Classifications are text. Multi-label strings use a vertical bar separator. Empty condition list means no conditions. Null means unavailable.
- Every row also includes Symbol, CaptureMode, SnapshotId, SessionId, ContinuitySegmentId, DataQuality, MissingDataReason, SchemaVersion and FeatureVersion. No request headers, secrets, authentication objects, provider message text or binary payloads are accepted by the mapping.

## Dataset columns

### market_depth · DepthRow

- string Exchange InstrumentToken Source
- long? LastTradedPrice LastTradedQuantity CumulativeVolume TotalBuyQuantity TotalSellQuantity
- long? BidPrice1 BidQuantity1
- int? BidOrderCount1
- long? BidPrice2 BidQuantity2
- int? BidOrderCount2
- long? BidPrice3 BidQuantity3
- int? BidOrderCount3
- long? BidPrice4 BidQuantity4
- int? BidOrderCount4
- long? BidPrice5 BidQuantity5
- int? BidOrderCount5
- long? AskPrice1 AskQuantity1
- int? AskOrderCount1
- long? AskPrice2 AskQuantity2
- int? AskOrderCount2
- long? AskPrice3 AskQuantity3
- int? AskOrderCount3
- long? AskPrice4 AskQuantity4
- int? AskOrderCount4
- long? AskPrice5 AskQuantity5
- int? AskOrderCount5

### order_book · BookRow

- string? BestBid BestAsk MidPrice Microprice MicropriceDeviation Spread SpreadPercentage Level1Imbalance Level3Imbalance Level5Imbalance WeightedImbalance TotalQuantityImbalance VisibleBidQuantity VisibleAskQuantity BidConcentration AskConcentration
- long? LargestBidQuantity LargestAskQuantity
- string Classification

### order_flow · FlowRow

- string PreviousSnapshotId BidContribution AskContribution RawOFI DivergenceClassification FlowClassification Source
- string? NormalizedOFI SignedFlowRatio CumulativeOFI PositiveFlow NegativeFlow PriceImpact AggressorDirection SignedVolume
- double? OFIZScore OFISlope OFIAcceleration QuoteUpdateFrequency WindowCoverage
- int? MicropriceDirection

### liquidity · LiquidityRow

- string? BidLiquidityChange AskLiquidityChange BidDropPercent AskDropPercent SpreadExpansionRatio
- double? BidReplenishmentRate AskReplenishmentRate WindowCoverage
- string LiquidityVacuumClassification AbsorptionClassification SupportDefenceState ResistanceDefenceState DivergenceType
- int LiquiditySeverity

### events · EventRow

- string EventId EventType EventState TriggeredConditions ConflictingConditions
- long DetectedAtUtc UpdatedAtUtc
- long? ResolvedAtUtc
- int InitialSeverity CurrentSeverity PeakSeverity
- string? TerminationReason

### diagnostics · DiagnosticRow

- string Reason
- long Count

The lists use C# types and ? for nullable values. The authoritative typed schema is backend/NiftyPrediction.Domain/Archive.cs. The writer checks names, types, nullability and row count before publication.

Book fields come from the same validated quote. Flow uses Phase 4's shortest window for sums, signed ratio, slope, Z and coverage. It requires a previous snapshot in the segment. No flow or liquidity values are invented for a baseline. SignedVolume and AggressorDirection stay null. Last-trade fields do not generate additional Mode 2 candle volume. Liquidity stores the two quote absorption states together, buying first. Support and resistance are the Phase 5 quote states. Event transitions store the state at observation with then-current peak, reasons and conditions. A resolution is a new row. Never backfill the original detection with later outcomes.

Synthetic, replay and live modes have separate partitions. Offline comparison reads the original partition without writing another archive. No generated file is in source control.
