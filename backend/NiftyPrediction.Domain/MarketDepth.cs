using System.Text.Json.Serialization;

namespace NiftyPrediction.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<MarketDepthQuality>))]
public enum MarketDepthQuality { UNAVAILABLE, VALID, PARTIAL, STALE, DUPLICATE, OUT_OF_ORDER, INVALID, MARKET_CLOSED }

[JsonConverter(typeof(JsonStringEnumConverter<DepthSide>))]
public enum DepthSide { Bid, Ask }

public readonly record struct MarketDepthLevel(DepthSide Side, int Level, decimal Price,
    long Quantity, int? NumberOfOrders);

public sealed record MarketDepthSnapshot(string Symbol, string Exchange, string InstrumentToken,
    DateTimeOffset ExchangeTimestampUtc, DateTimeOffset ReceivedTimestampUtc, long? SequenceNumber,
    decimal? LastTradedPrice, long? LastTradedQuantity, decimal? TotalBuyQuantity, decimal? TotalSellQuantity,
    long? CumulativeTradedVolume, IReadOnlyList<MarketDepthLevel> BidLevels,
    IReadOnlyList<MarketDepthLevel> AskLevels, MarketDepthQuality DataQuality, string Source);

public sealed record OrderBookImbalanceResult(decimal? BestBid, decimal? BestAsk, decimal? Spread,
    decimal? MidPrice, decimal? SpreadPercent, decimal? VisibleBidQuantity, decimal? VisibleAskQuantity,
    decimal? Obi1, decimal? Obi3, decimal? Obi5, decimal? WeightedImbalance,
    decimal? Microprice, decimal? MicropriceDeviation, decimal? BidConcentration, decimal? AskConcentration,
    MarketDepthLevel? LargestBid, MarketDepthLevel? LargestAsk, decimal? BuySellQuantityRatio,
    decimal? ProviderTotalImbalance, string Classification);

public sealed record MarketDepthRollingStatistics(int WindowSeconds, int ValidObservationCount,
    double Coverage, double UpdatesPerSecond, decimal? CurrentImbalance = null,
    decimal? AverageImbalance = null, decimal? TimeWeightedAverageImbalance = null,
    decimal? MinimumImbalance = null, decimal? MaximumImbalance = null,
    double? StandardDeviation = null, decimal? ImbalanceChange = null, double? SlopePerSecond = null,
    decimal? BidQuantityChange = null, decimal? AskQuantityChange = null, decimal? AverageSpread = null,
    decimal? SpreadExpansion = null, decimal? BidConcentrationChange = null, decimal? AskConcentrationChange = null);
