using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class LiquidityOptions
{
    public const string Section="BelV2:Liquidity";
    public bool Enabled { get; set; }
    public bool EnableSignalR { get; set; }
    public int MinimumObservations { get; set; }=10;
    public double MinimumCoverage { get; set; }=.8;
    public decimal WatchDropPercent { get; set; }=30;
    public decimal HighDropPercent { get; set; }=50;
    public decimal ExtremeDropPercent { get; set; }=70;
    public decimal HysteresisPercent { get; set; }=5;
    public int MinimumPersistenceMilliseconds { get; set; }=3000;
    public int CooldownSeconds { get; set; }=30;
    public int EventExpirySeconds { get; set; }=120;
    public int MaxHistory { get; set; }=256;
    public int PublishIntervalMilliseconds { get; set; }=1000;
    public int[] RollingWindowsSeconds { get; set; }=[5,15,30,60,180,300];
    public decimal WideningRatio { get; set; }=1.25m;
    public decimal ExpansionRatio { get; set; }=1.5m;
    public decimal ExtremeRatio { get; set; }=2.5m;
    public int VacuumScore { get; set; }=4;
    public double RapidQuotesPerSecond { get; set; }=10;
    public TimeSpan Persistence => TimeSpan.FromMilliseconds(MinimumPersistenceMilliseconds);
    public void Validate()
    {
        if (MinimumObservations<2 || !double.IsFinite(MinimumCoverage) || MinimumCoverage is <=0 or >1 ||
            WatchDropPercent<=0 || WatchDropPercent>=HighDropPercent || HighDropPercent>=ExtremeDropPercent ||
            ExtremeDropPercent>100 || HysteresisPercent<0 || HysteresisPercent>=WatchDropPercent ||
            MinimumPersistenceMilliseconds is <1 or >60000 || CooldownSeconds is <0 or >3600 ||
            EventExpirySeconds is <1 or >86400 || EventExpirySeconds<=Persistence.TotalSeconds ||
            MaxHistory is <1 or >4096 || PublishIntervalMilliseconds is <100 or >60000 ||
            RollingWindowsSeconds is not { Length: >0 and <=12 } ||
            RollingWindowsSeconds.Any(x=>x is <1 or >3600) ||
            !RollingWindowsSeconds.SequenceEqual(RollingWindowsSeconds.Distinct().Order()) ||
            WideningRatio<=1 || ExpansionRatio<=WideningRatio || ExtremeRatio<=ExpansionRatio ||
            VacuumScore is <1 or >10 || !double.IsFinite(RapidQuotesPerSecond) || RapidQuotesPerSecond<=0)
            throw new InvalidOperationException("Invalid BelV2 liquidity settings.");
    }
}

public interface ILiquidityReader { LiquidityView ReadLiquidity(); }
public interface IBelLiquidityDetectionService
{
    LiquidityDetectionResult? Current => null;
    double? Coverage => null;
    EventChange[] DrainChanges()=>[];
    bool Enabled { get; }
    void Accept(MarketDepthSnapshot book, OrderBookImbalanceResult obi, OrderFlowSnapshot? flow);
    void Reset(string reason);
    LiquidityView Read(BelDepthStatus depth);
}

public interface ILiquidityStatisticsService
{
    void Reset();
    LiquidityRollingStatistics[] Observe(DateTimeOffset at, OrderBookImbalanceResult obi);
    (double? Percentile,double? Z) CompareSpread(decimal spread);
    long EvictedObservations { get; }
}

public interface ILiquidityCalculator
{
    void Reset();
    LiquidityDetectionResult Calculate(MarketDepthSnapshot old, MarketDepthSnapshot book,
        OrderBookImbalanceResult obi, OrderFlowSnapshot flow, LiquidityRollingStatistics window,
        (double? Percentile,double? Z) distribution, DateTimeOffset available);
}

public interface ILiquidityEventDetector
{
    EventChange[] DrainChanges()=>[];
    void Update(LiquidityDetectionResult result);
    void Invalidate(DateTimeOffset time,string reason);
    LiquidityEvent[] Active { get; }
    LiquidityEvent[] History { get; }
    long Created { get; }
    long Suppressed { get; }
    long Evicted { get; }
}
