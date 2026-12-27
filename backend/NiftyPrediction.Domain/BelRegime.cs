namespace NiftyPrediction.Domain;

public sealed record RegimeState(string Trend,string Volatility,string Structure)
{
    public static readonly RegimeState Unknown=new("UNKNOWN","UNKNOWN","UNKNOWN");
}
public sealed record RegimeContext(DateTimeOffset? EndUtc,Dictionary<string,decimal?> RelativeStrength,
    string? Broad,string? Sector,string? Alignment);
public sealed record RegimeExtras(MicroContext? Micro,DerivativeView? Derivatives);
public sealed record RegimeFeatures(decimal Close,decimal Ema9,decimal Ema20,decimal LongEma,
    decimal Slope9,decimal Slope20,decimal LongSlope,decimal Adx,decimal PlusDI,decimal MinusDI,
    decimal VwapDistance,decimal VwapSlope,bool HigherHigh,bool HigherLow,bool LowerHigh,bool LowerLow,
    string OpeningPosition,decimal SupportDistance,decimal ResistanceDistance,
    decimal R1,decimal R3,decimal R5,decimal R15,decimal R30,decimal RelativeVolume,
    decimal Atr,decimal Natr,decimal AtrPercentile,double RealizedVolatility,double Bandwidth,
    decimal Expansion,decimal Compression,decimal VolatilityAcceleration,decimal Drawdown,decimal Bounce,
    RegimeContext Context);
public sealed record RegimeTransition(string Name,string Dimension,string Previous,string Current,
    DateTimeOffset FirstDetectedUtc,DateTimeOffset ConfirmedUtc,TimeSpan PriorDuration,string[] Evidence,string Quality);
public sealed record BelMarketRegimeResult(DateTimeOffset TimestampUtc,DateTimeOffset ReceivedUtc,DateTimeOffset AvailableAtUtc,
    RegimeState Regime,RegimeState Candidate,RegimeFeatures? Features,RegimeExtras? Advanced,
    string[] Supporting,string[] Conflicts,RegimeTransition[] Transitions,
    string DataQuality,string? MissingReason,string Source,Dictionary<string,bool> Availability)
{
    public const string Version="BEL-REGIME-1";
    public string FeatureVersion=>Version;
    public bool ResearchOnly=>true;
    public string Symbol=>"BEL";
    public double Coverage=>Availability.Count(x=>x.Value)/(double)Availability.Count;
}
