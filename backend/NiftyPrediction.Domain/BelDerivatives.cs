namespace NiftyPrediction.Domain;

public sealed record BelDerivativeInstrument(string TradingSymbol,string InstrumentToken,string Exchange,
    string ContractType,DateOnly? ExpiryDate,decimal? StrikePrice,string? OptionType,int LotSize,decimal TickSize)
{
    public string Symbol=>"BEL";
}
public sealed record BelExpiryInformation(BelDerivativeInstrument Cash,BelDerivativeInstrument[] Futures,
    BelDerivativeInstrument[] Options,DateOnly[] Expiries,DateTimeOffset MasterAvailableAtUtc);

public sealed record BelDerivativeQuality(string DataQuality,string? MissingDataReason,double QuoteAgeSeconds,
    double? TradeAgeSeconds,bool FreshQuote,bool FreshTrade,bool FreshOI,bool Liquid);

public sealed record ProviderField(decimal Value,DateTimeOffset ExchangeTimestampUtc,DateTimeOffset AvailableAtUtc,
    string Source);
public sealed record BelGreeks(ProviderField? ImpliedVolatility,ProviderField? Delta,ProviderField? Gamma,
    ProviderField? Theta,ProviderField? Vega);
public sealed record DerivativeQuote(BelDerivativeInstrument Instrument,DateTimeOffset ExchangeTimestampUtc,
    DateTimeOffset ReceivedTimestampUtc,DateTimeOffset AvailableAtUtc,DateTimeOffset? LastTradeTimestampUtc,
    decimal? LastTradedPrice,long? OpenInterest,long? TradedVolume,decimal? BidPrice,decimal? AskPrice,
    long? BidQuantity,long? AskQuantity,long? SequenceNumber,string Source,BelGreeks? Greeks=null)
{
    public const string Version="BEL-DERIVATIVES-1";
    public string FeatureVersion=>Version;
}
public sealed record BelOpenInterestSnapshot(DateTimeOffset CurrentTimestampUtc,DateTimeOffset? ReferenceTimestampUtc,
    long? OpenInterest,long? PreviousOpenInterest,long? Change,decimal? ChangePercent);
public sealed record Positioning(string Classification,decimal? PriceChange,decimal? ReturnPercent,
    BelOpenInterestSnapshot OI,string[] Supporting,string[] Conflicting,BelDerivativeQuality Freshness);
public sealed record BelFuturesSnapshot(DerivativeQuote Quote,BelDerivativeQuality Quality,
    Dictionary<string,BelOpenInterestSnapshot> References,Positioning Positioning,decimal? Spread,
    decimal? VisibleLiquidity,int DaysToExpiry,long? OIAcceleration,long? VolumeAcceleration);
public sealed record BelDerivativesFeatures(BelFuturesSnapshot? Current,BelFuturesSnapshot? Next,
    decimal? SpotPrice,decimal? Basis,decimal? BasisPercent,decimal? BasisChange,string? PremiumDiscount,
    decimal? SpotReturnPercent,decimal? DivergencePercent,decimal? CalendarSpread,string RolloverStatus);
public sealed record BelOptionSnapshot(BelDerivativeInstrument Instrument,string Moneyness,DerivativeQuote? Quote,
    BelDerivativeQuality? Quality,BelOpenInterestSnapshot? OI,BelGreeks? Greeks);
public sealed record BelOptionChainSnapshot(DateOnly Expiry,decimal Atm,decimal[] Strikes,
    BelOptionSnapshot[] Contracts,string Coverage,int ExpectedLegs,int FreshLegs)
{
    public bool SpotFresh {get;init;}=true;
    public int MonitoredLegs=>Contracts.Length;
    public int FreshQuoteLegs=>Contracts.Count(x=>x.Quality?.FreshQuote==true);
    public int StaleOrMissingLegs=>Contracts.Length-FreshQuoteLegs;
}
public sealed record StrikeMeasure(decimal Strike,decimal Value);
public sealed record OptionSide(decimal? TotalOI,decimal? Change,decimal? Volume,long? AtmOI,
    StrikeMeasure? Highest,StrikeMeasure? LargestIncrease,StrikeMeasure? LargestReduction,
    decimal? Concentration,decimal? DistanceToPeak);
public sealed record PcrChange(int Minutes,DateTimeOffset ReferenceUtc,string[] MatchedTokens,
    decimal? OIChange,decimal? VolumeChange);
public sealed record OptionPositioning(OptionSide Calls,OptionSide Puts,decimal? PcrOI,decimal? PcrVolume,
    PcrChange[] Changes,string Scope);
public sealed record Volatility(string Status,decimal? CallIV,decimal? PutIV,decimal? AtmIV,
    decimal? PutMinusCall,decimal? Change,decimal? Acceleration,decimal? Skew,
    decimal? NextIV,decimal? TermSpread);
public sealed record OptionsFeatures(BelOptionChainSnapshot Chain,OptionPositioning Positioning,
    Volatility Volatility,decimal? VolumeAcceleration);
public sealed record BelDerivativesDiagnostics(long Accepted,long Rejected,long Dropped,int QueueDepth,
    int PeakQueue,int Planned,long ArchiveDrops,string? LastReason)
{
    public IReadOnlyDictionary<string,long> RejectionCounts {get;init;}=new Dictionary<string,long>();
    public DerivativeRejection? LastRejection {get;init;}
}
public sealed record DerivativeRejection(string Reason,string? InstrumentToken,long? ExchangeMilliseconds,long? SequenceNumber,
    DateTimeOffset ReceivedUtc);
public sealed record MicroContext(DateTimeOffset ExchangeTimestampUtc,DateTimeOffset AvailableAtUtc,
    decimal? Obi5,OrderFlowSnapshot? Flow,LiquidityDetectionResult? Liquidity)
{
    public OrderBookImbalanceResult? Book {get;init;}
    public MarketDepthRollingStatistics[]? DepthWindows {get;init;}
    public OrderFlowRollingStatistics[]? FlowWindows {get;init;}
    public LiquidityRollingStatistics[]? LiquidityWindows {get;init;}
}
public sealed record Divergence(DateTimeOffset DetectedUtc,int WindowMinutes,string[] Conditions,
    string[] Conflicts,MicroContext? Context,string Source);
public sealed record DerivativeView(DateTimeOffset DecisionUtc,DerivativeQuote? Spot,BelDerivativesFeatures Futures,
    OptionsFeatures[] Options,Divergence Divergence);
