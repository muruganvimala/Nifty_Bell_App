using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class LiquidityCalculator(LiquidityOptions o, MarketDepthOptions depth) : ILiquidityCalculator
{
    private LiquiditySide _bid=new(o,depth,true), _ask=new(o,depth,false);
    private LiquidityEvidence _buy=new(o,true), _sell=new(o,false);
    private DateTimeOffset? _wide;
    private decimal? _spreadAnchor,_impact;
    private readonly Dictionary<string,DateTimeOffset> _starts=new();

    public void Reset()
    {
        _bid=new(o,depth,true); _ask=new(o,depth,false);
        _buy=new(o,true); _sell=new(o,false);
        _wide=null; _spreadAnchor=_impact=null;
        _starts.Clear();
    }

    public LiquidityDetectionResult Calculate(MarketDepthSnapshot old, MarketDepthSnapshot book,
        OrderBookImbalanceResult obi, OrderFlowSnapshot flow,LiquidityRollingStatistics w,
        (double? Percentile,double? Z) distribution, DateTimeOffset available)
    {
        bool ready=w.DataQuality==LiquidityQuality.VALID;
        var t=book.ReceivedTimestampUtc;
        var bid=_bid.Measure(old.BidLevels,book.BidLevels,w.MedianBid,t,ready);
        var ask=_ask.Measure(old.AskLevels,book.AskLevels,w.MedianAsk,t,ready);
        var d=flow.Dynamics;
        var spread=Stress(obi.Spread!.Value,d.SpreadExpansionPerSecond,w,distribution,t);
        var x=new LiquiditySnapshot(book.Symbol,book.ExchangeTimestampUtc,t,available,book.SequenceNumber,
            flow.BestBid,flow.BestAsk,obi.MidPrice!.Value,obi.Microprice,bid,ask,spread,obi.Obi5,
            flow.Flow.RawOfi,flow.NormalizedOfi,d.Acceleration,obi.MicropriceDeviation,
            d.PriceResponsePerShare is {} impact?Math.Abs(impact):null,flow.UnsignedVolumeChange);
        var conditions=new List<string>();
        var conflicts=new List<string>();
        int score=0;
        void Add(bool yes,string name,int points=1)
        {
            if (!yes) return;
            conditions.Add(name);
            score+=points;
        }
        bool b=bid.Severity is "HIGH" or "EXTREME", a=ask.Severity is "HIGH" or "EXTREME";
        bool thinner=bid.VisibleQuantity>0 && obi.BidConcentration<Concentration(old.BidLevels) && b ||
            ask.VisibleQuantity>0 && obi.AskConcentration<Concentration(old.AskLevels) && a;
        Add(b,"BID_DEPTH_LOSS",2);
        Add(a,"ASK_DEPTH_LOSS",2);
        Add(spread.ExpansionRatio>=o.ExpansionRatio,"WIDE_SPREAD");
        Add(b && d.Acceleration<0 || a && d.Acceleration>0,"DIRECTIONAL_ACCELERATION");
        Add(thinner,"THINNER_BEST");
        Add(x.PriceImpact>_impact,"INCREASED_IMPACT");
        Add(b && x.MicropriceDeviation<0 || a && x.MicropriceDeviation>0,"MICROPRICE_PRESSURE");
        Add(w.QuoteIntensity>=o.RapidQuotesPerSecond,"RAPID_QUOTES");
        Add(b && bid.Replenishment.Quantity==0 || a && ask.Replenishment.Quantity==0,"NO_REFILL");
        _impact=x.PriceImpact;
        if (bid.Replenishment.Persistent || ask.Replenishment.Persistent) conflicts.Add("PERSISTENT_REFILL");
        if (b && x.OrderFlowImbalance>0 || a && x.OrderFlowImbalance<0) conflicts.Add("OPPOSING_OFI");
        if (bid.BoundaryExits+ask.BoundaryExits>0) conflicts.Add("VISIBLE_CUTOFF_CHANGED");
        if (bid.Severity=="WATCH") conditions.Add("BID_WATCH");
        if (ask.Severity=="WATCH") conditions.Add("ASK_WATCH");
        var classification=!ready?LiquidityClassification.INSUFFICIENT_DATA:
            score<o.VacuumScore || !(b||a)?LiquidityClassification.NORMAL_LIQUIDITY:
            b && a?LiquidityClassification.TWO_SIDED_LIQUIDITY_VACUUM:
            b?LiquidityClassification.BID_LIQUIDITY_VACUUM:LiquidityClassification.ASK_LIQUIDITY_VACUUM;
        var opposition=conflicts.ToArray();
        var buying=_buy.Observe(x,flow,w);
        var selling=_sell.Observe(x,flow,w);
        return new(x,classification,score,buying,selling,_buy.Defend(x,book,w),_sell.Defend(x,book,w),
            Divergence(x,flow,w,opposition),conditions.ToArray(),opposition,w.DataQuality,w.MissingDataReason);
    }

    private static decimal? Concentration(IReadOnlyList<MarketDepthLevel> side)
    {
        decimal total=0;
        foreach(var l in side) total+=l.Quantity;
        return total>0?side[0].Quantity/total:null;
    }

    private SpreadStress Stress(decimal spread,double? rate,LiquidityRollingStatistics w,
        (double? Percentile,double? Z) dist,DateTimeOffset time)
    {
        decimal? reference=_spreadAnchor??w.MedianSpread;
        decimal? ratio=reference>0?spread/reference:null;
        double? recovered=null;
        string state="INSUFFICIENT_DATA";
        if (w.DataQuality!=LiquidityQuality.VALID || !ratio.HasValue)
        { _wide=null; _spreadAnchor=null; }
        else if (ratio>=o.WideningRatio)
        {
            _wide??=time;
            _spreadAnchor??=reference;
            state=ratio>=o.ExtremeRatio?"EXTREME_SPREAD":ratio>=o.ExpansionRatio?"SPREAD_EXPANSION":"SPREAD_WIDENING";
        }
        else
        {
            recovered=(time-_wide)?.TotalSeconds;
            state=_wide==null?"NORMAL_SPREAD":"SPREAD_RECOVERY";
            _wide=null; _spreadAnchor=null;
        }
        return new(spread,w.MedianSpread,ratio,rate,dist.Percentile,dist.Z,(time-_wide)?.TotalSeconds??0,recovered,state);
    }

    private LiquidityDivergence[] Divergence(LiquiditySnapshot x,OrderFlowSnapshot flow,
        LiquidityRollingStatistics w,string[] conflicts)
    {
        if (w.DataQuality!=LiquidityQuality.VALID) { _starts.Clear(); return []; }
        var result=new List<LiquidityDivergence>();
        var d=flow.Dynamics;
        void Signal(string type,bool active)
        {
            if (!active) { _starts.Remove(type); return; }
            _starts.TryAdd(type,x.AvailableAtUtc);
            result.Add(new(type,w.Seconds,(x.AvailableAtUtc-_starts[type]).TotalSeconds,x.AvailableAtUtc,
                d.MidChange,x.Bid.Change,x.Ask.Change,x.OrderFlowImbalance,d.Change,conflicts,w.DataQuality));
        }
        Signal("PRICE_DOWN_BID_IMPROVING",d.MidChange<0 && x.Bid.Change>0);
        Signal("PRICE_UP_ASK_INCREASING",d.MidChange>0 && x.Ask.Change>0);
        Signal("FLAT_BID_LOSS",d.MidChange==0 && x.Bid.DropSeconds>=o.Persistence.TotalSeconds);
        Signal("FLAT_ASK_LOSS",d.MidChange==0 && x.Ask.DropSeconds>=o.Persistence.TotalSeconds);
        Signal("LIMITED_DECLINE",d.NegativeSeconds>=o.Persistence.TotalSeconds && Math.Abs(d.MidChange)<=w.MedianSpread);
        Signal("LIMITED_RISE",d.PositiveSeconds>=o.Persistence.TotalSeconds && Math.Abs(d.MidChange)<=w.MedianSpread);
        Signal("LOWER_LOW_FLOW_IMPROVING",x.MidPrice<w.LowestMid && d.DivergenceCandidates.Contains("PRICE_DOWN_FLOW_IMPROVING"));
        Signal("HIGHER_HIGH_FLOW_DETERIORATING",x.MidPrice>w.HighestMid && d.DivergenceCandidates.Contains("PRICE_UP_FLOW_DETERIORATING"));
        return result.ToArray();
    }
}
