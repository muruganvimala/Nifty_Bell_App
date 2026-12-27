using System.Text.Json.Serialization;

namespace NiftyPrediction.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<LiquidityQuality>))]
public enum LiquidityQuality { UNAVAILABLE, INSUFFICIENT_DATA, VALID, STALE, INVALID }

[JsonConverter(typeof(JsonStringEnumConverter<LiquidityClassification>))]
public enum LiquidityClassification
{
    UNAVAILABLE, INSUFFICIENT_DATA, NORMAL_LIQUIDITY,
    BID_LIQUIDITY_VACUUM, ASK_LIQUIDITY_VACUUM, TWO_SIDED_LIQUIDITY_VACUUM
}

[JsonConverter(typeof(JsonStringEnumConverter<LiquidityEventState>))]
public enum LiquidityEventState { DETECTED, ACTIVE, STRENGTHENING, WEAKENING, RESOLVED, EXPIRED, INVALIDATED }

public sealed record Recovery(decimal Quantity, decimal? Percentage, double? DurationSeconds,
    double? SharesPerSecond, int EventCount, decimal? DepthRecoveryRatio, double PersistenceSeconds,
    bool Persistent, bool Increased);

public sealed record SideLiquidity(decimal VisibleQuantity, decimal Change, decimal? DropPercent,
    decimal? BestDropPercent, decimal? TopThreeDropPercent, decimal? TopFiveDropPercent,
    decimal? WeightedDropPercent, decimal? MatchedDropPercent, int ReducedAtSamePrice,
    int Disappeared, int BoundaryExits, string Severity, double DropSeconds, Recovery Replenishment);

public sealed record SpreadStress(decimal Current, decimal? Median, decimal? ExpansionRatio, double? Rate,
    double? Percentile, double? ZScore, double PersistenceSeconds, double? RecoverySeconds, string Classification);

public sealed record LiquidityRollingStatistics(int Seconds, long Observations, int OccupiedSeconds,
    double Coverage, double RetainedSeconds, decimal? MedianBid, decimal? MedianAsk, decimal? MedianSpread,
    decimal? Support, decimal? Resistance, decimal? LowestMid, decimal? HighestMid, double? MidVolatility,
    double QuoteIntensity, LiquidityQuality DataQuality, string? MissingDataReason,
    decimal? BidDropPercent=null, decimal? AskDropPercent=null);

public sealed record LiquiditySnapshot(string Symbol, DateTimeOffset ExchangeTimestampUtc,
    DateTimeOffset ReceivedTimestampUtc, DateTimeOffset AvailableAtUtc, long? SequenceNumber,
    decimal BestBid, decimal BestAsk, decimal MidPrice, decimal? Microprice,
    SideLiquidity Bid, SideLiquidity Ask, SpreadStress Spread, decimal? OrderBookImbalance,
    decimal OrderFlowImbalance, decimal? NormalizedOrderFlow, double? OfiAcceleration,
    decimal? MicropriceDeviation, decimal? PriceImpact, long? UnsignedVolumeChange,
    string Source="SmartAPI.SnapQuote.QUOTE_ESTIMATE");

public sealed record Defence(string Classification, decimal? Level, decimal? Distance, decimal? QuantityAtLevel);

public sealed record Absorption(string Classification, double PressureSeconds, decimal PriceResponse,
    double? VolatilityUnits, int Refills, decimal? RecoveryRatio, decimal? OfiChange,
    DateTimeOffset? ObservedUtc, DateTimeOffset? DetectedUtc, DateTimeOffset? StrengthenedUtc,
    DateTimeOffset? FailedUtc, DateTimeOffset? ExpiredUtc, bool TradeConfirmed=false);

public sealed record LiquidityDivergence(string Type, int WindowSeconds, double DurationSeconds,
    DateTimeOffset DetectedUtc, decimal MidChange, decimal BidChange, decimal AskChange, decimal RawOfi,
    decimal? OfiChange, string[] Conflicts, LiquidityQuality Quality);

public sealed record LiquidityDetectionResult(LiquiditySnapshot Snapshot, LiquidityClassification Classification,
    int SeverityScore, Absorption Buying, Absorption Selling, Defence Support, Defence Resistance,
    LiquidityDivergence[] Divergences, string[] TriggeredConditions, string[] ConflictingConditions,
    LiquidityQuality DataQuality, string? MissingDataReason, bool ResearchOnly=true);

public sealed record LiquidityEvent(Guid Id, string Symbol, string EventType, LiquidityEventState State,
    DateTimeOffset DetectedUtc, DateTimeOffset UpdatedUtc, DateTimeOffset? ResolutionUtc,
    LiquiditySnapshot Initial, LiquiditySnapshot Latest, int PeakSeverity, double DurationSeconds,
    LiquidityQuality Quality, string? TerminationReason, Absorption? AbsorptionTimeline=null);

public sealed record LiquidityDiagnostics(long Processed, long Discontinuities, long EvictedObservations,
    long QueueDrops, long ProcessingErrors, double? AverageProcessingMicroseconds, string? LastReset,
    long EventsCreated, long SuppressedDuplicates, long HistoryEvictions);

public sealed record LiquidityStatus(string Symbol, string CollectorStatus, LiquidityQuality DataQuality,
    string? MissingDataReason, double? DataAgeMilliseconds, LiquidityDiagnostics Diagnostics, bool ResearchOnly=true);

public sealed record LiquidityView(LiquidityStatus Status, LiquidityDetectionResult? Latest,
    IReadOnlyList<LiquidityRollingStatistics> Statistics, IReadOnlyList<LiquidityEvent> ActiveEvents,
    IReadOnlyList<LiquidityEvent> History);
