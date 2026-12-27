using System.Text.Json.Serialization;

namespace NiftyPrediction.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<OrderFlowQuality>))]
public enum OrderFlowQuality { UNAVAILABLE, BASELINE, VALID, INSUFFICIENT_DATA, STALE, INVALID }

[JsonConverter(typeof(JsonStringEnumConverter<OrderFlowClassification>))]
public enum OrderFlowClassification
{
    UNAVAILABLE, STALE, INSUFFICIENT_DATA, NEUTRAL_FLOW, BUY_FLOW, STRONG_BUY_FLOW,
    SELL_FLOW, STRONG_SELL_FLOW, FLOW_REVERSAL_UP, FLOW_REVERSAL_DOWN
}

[JsonConverter(typeof(JsonStringEnumConverter<TradeDirectionSource>))]
public enum TradeDirectionSource { UNKNOWN, EXCHANGE_PROVIDED, QUOTE_RULE_ESTIMATE, TICK_RULE_ESTIMATE, CANDLE_ESTIMATE }

public sealed record VisibleFlow(int Levels, decimal Net, decimal WeightedNet,
    int NewPrices, int DisappearedPrices, int ChangedQueues, int BoundaryEntries, int BoundaryExits);

public sealed record OrderFlowImbalanceResult(decimal BidContribution, decimal AskContribution,
    VisibleFlow TopThree, VisibleFlow TopFive)
{
    public decimal RawOfi => BidContribution - AskContribution;
    public decimal Gross => Math.Abs(BidContribution) + Math.Abs(AskContribution);
}

public sealed record OrderFlowRollingStatistics(int WindowSeconds, int ObservationCount,
    double Coverage, double UpdatesPerSecond, decimal RawSum, decimal PositiveSum, decimal NegativeSum,
    decimal? NormalizedOfi, decimal? SignedFlowRatio, double? ZScore, decimal Average,
    double StandardDeviation, decimal? MaximumPositive, decimal? MaximumNegative,
    double? SlopePerSecond, double? Acceleration, OrderFlowQuality DataQuality, string? MissingReason);

public sealed record FlowDynamics(decimal? Change, double? Rate, double? Acceleration,
    double? BuyingPressureAcceleration, double? SellingPressureAcceleration,
    double? BidLiquidityPerSecond, double? AskLiquidityPerSecond, double? SpreadExpansionPerSecond,
    int? MicropriceDirection, decimal MidChange, decimal? PriceResponsePerShare, bool Reversal,
    double PositiveSeconds, double NegativeSeconds, string[] DivergenceCandidates);

public sealed record OrderFlowSnapshot(string Symbol, DateTimeOffset ExchangeTimestampUtc,
    DateTimeOffset ReceivedTimestampUtc, DateTimeOffset PreviousExchangeTimestampUtc,
    long? SequenceNumber, long? PreviousSequenceNumber, decimal BestBid, decimal BestAsk,
    long BidQuantity, long AskQuantity, OrderFlowImbalanceResult Flow, decimal CumulativeOfi,
    decimal? NormalizedOfi, FlowDynamics Dynamics, decimal? LastTradedPrice, long? LastTradedQuantity,
    long? CumulativeTradedVolume, long? UnsignedVolumeChange, double? VolumePerSecond,
    TradeDirectionSource DirectionSource = TradeDirectionSource.UNKNOWN, decimal? SignedVolumeDelta = null,
    string Source = "SmartAPI.SnapQuote.SNAPSHOT_ESTIMATE");

public sealed record OrderFlowDiagnostics(long AcceptedSnapshots, long Comparisons, long Resets,
    string? LastReset, long ProcessingErrors, double? AverageProcessingMicroseconds,
    long DroppedPackets, long Gaps, long Duplicates, long OutOfOrder, long Reconnects);

public sealed record FlowStatus(string Symbol, string CollectorStatus, OrderFlowQuality DataQuality,
    bool FeatureAvailable, double? DataAgeMilliseconds, OrderFlowClassification Classification,
    DateTimeOffset? ClassificationTimestampUtc, string Reason, string[] TriggeredConditions,
    string[] ConflictingMeasurements, OrderFlowDiagnostics Diagnostics, bool ResearchOnly = true);

public sealed record FlowView(FlowStatus Status, OrderFlowSnapshot? Latest,
    IReadOnlyList<OrderFlowRollingStatistics> Statistics);
