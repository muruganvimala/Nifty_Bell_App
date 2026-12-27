using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class RecoveryOptions
{
    public bool Enabled {get;set;}=true;
    public bool Live {get;set;}
    public bool SignalR {get;set;}
    public bool Archive {get;set;}
    public decimal Decline {get;set;}=.005m;
    public decimal AtrMultiple {get;set;}=3m;
    public decimal Recover {get;set;}=.003m;
    public int Lifetime {get;set;}=45;
    public int Persistence {get;set;}=2;
    public void Validate()
    {
        if(Decline is <=0 or >=1 || AtrMultiple<=0 || Recover is <=0 or >=1 ||
            Lifetime is <5 or >375 || Persistence is <1 or >5) throw new ArgumentException("Invalid recovery settings");
    }
}

public sealed class BelBaseFormationService
{
    public static decimal Low(MovementInputs x)=>x.Indicators.Close-Math.Max(0,x.Body)-x.LowerWick;
    public static decimal High(MovementInputs x)=>x.Indicators.Close-Math.Min(0,x.Body)+x.UpperWick;

    public BaseEvidence Calculate(IReadOnlyList<MovementInputs> bars)
    {
        var x=bars[^1];var prev=bars[^2];
        var recent=bars.TakeLast(5).ToArray();
        var low=recent.Min(Low);var high=recent.Max(High);
        var trough=bars.SkipLast(1).TakeLast(10).MinBy(Low)!;
        bool wick=x.LowerWick>=Math.Max(Math.Abs(x.Body),.3m*x.PriorAtr);
        bool higher=Low(x)>Low(prev);
        bool eases=x.Indicators.R1>prev.Indicators.R1 && (x.VolumeChange<0 || x.Body>=0);
        bool divergence=Low(x)<Low(trough) && x.Rsi>=trough.Rsi+3;
        int tests=recent.Count(b=>Low(b)<=low+.4m*x.PriorAtr);
        bool compressed=high-low<=2.5m*x.PriorAtr;
        return new(Low(x),High(x),x.PriorAtr,tests,higher,compressed,wick,eases,divergence,
            compressed && tests>=2 && x.Indicators.Close>low && x.Indicators.R3>-.0015m);
    }
}

// Each replay and the live stream own separate instances. Only closed observations enter the state.
public sealed class BelRecoveryDetectionService(RecoveryOptions o,BelBaseFormationService bases,
    MarketRegimeOptions regimes,string mode="Either")
{
    private readonly List<MovementInputs> bars=[];
    private DateTimeOffset? last,decline,forming,baseConfirmed,warning,confirmation,failure;
    private string state="UNAVAILABLE",baseState="NONE";
    private decimal peak,support,floor,atr,drop;
    private bool bounced;
    private int baseRun,weakRun,earlyRun,reclaimRun;
    private void Reset()
    {
        bars.Clear();bounced=false;
        decline=forming=baseConfirmed=warning=confirmation=failure=null;
        baseRun=weakRun=earlyRun=reclaimRun=0;
        peak=support=floor=atr=drop=0;
        baseState="NONE";
    }

    public RecoveryRow Observe(MovementRow row,DateTimeOffset now)
    {
        var t=row.ObservationUtc;
        if(t<=last || now<row.DecisionUtc || row.DecisionUtc<row.AvailableAtUtc || row.AvailableAtUtc<t)
            throw new ArgumentException("Noncausal or duplicate recovery observation");
        var prior=state;var oldBase=baseState;
        bool gap=last.HasValue && t-last!=TimeSpan.FromMinutes(1);
        last=t;
        if(gap || failure!=null || now-decline>=TimeSpan.FromMinutes(o.Lifetime)) Reset();
        List<string> reasons=[];
        Dictionary<string,bool> candidates=[];
        BaseEvidence? b=null;
        RecoveryContext? context=null;
        var x=row.Features;
        var price=x?.Indicators.Close;
        string? missing=row.MissingReason;
        RecoveryRow Result(string next)
        {
            state=next;
            return new(t,row.AvailableAtUtc,now,row.Source,missing==null?row.DataQuality:"UNKNOWN",missing,mode,
                decline is {} d?$"BEL-{mode}-{d.UtcTicks}":null,state,prior,state!=prior,baseState,baseState!=oldBase,
                decline,forming,baseConfirmed,warning,confirmation,failure,price,decline==null?null:peak,
                decline==null?null:support,decline==null?null:floor,decline==null?null:drop/peak,
                decline==null?null:drop/atr,decline==null?null:price/floor-1,b,context,reasons.ToArray(),
                candidates,row.Availability);
        }
        if(x==null || row.DataQuality!="VALID" || x.PriorAtr<=0 || now-t>TimeSpan.FromSeconds(regimes.FreshSeconds))
        {
            Reset();
            missing??=now-t>TimeSpan.FromSeconds(regimes.FreshSeconds)?"STALE":"INVALID";
            return Result(missing=="WARMUP"?"INSUFFICIENT_DATA":"UNAVAILABLE");
        }
        bars.Add(x);
        if(bars.Count>31) bars.RemoveAt(0);
        if(bars.Count<6){missing="RECOVERY_WARMUP";return Result("INSUFFICIENT_DATA");}
        b=bases.Calculate(bars);
        var f=x.Indicators;
        var prev=bars[^2];
        var fresh=BelMovementService.Fresh(x.Advanced,now,regimes.FreshSeconds);
        var m=fresh?.Micro;
        var l=m?.Liquidity is {DataQuality:LiquidityQuality.VALID} valid?valid:null;
        var future=fresh?.Derivatives?.Futures.Current;
        var absorption=l?.Buying.Classification;
        context=new(l?.Snapshot.Bid.Replenishment.Persistent,
            m?.Flow?.NormalizedOfi is {} ofi?ofi>0:null,
            absorption==null?null:absorption.EndsWith("ABSORPTION_CANDIDATE") || absorption.EndsWith("ABSORPTION_STRENGTHENING"),
            future?.Quality is {FreshQuote:true,FreshTrade:true,FreshOI:true}?
                future.Positioning.Classification=="SHORT_COVERING_CANDIDATE":null,
            f.Context.Broad==null?null:f.Context.Broad=="BULLISH",
            f.Context.Sector==null?null:f.Context.Sector=="RISING");
        if(decline==null)
        {
            var top=bars.SkipLast(1).Max(y=>y.Indicators.Close);
            var loss=top-f.Close;
            bool pct=loss>=top*o.Decline,scaled=loss>=x.PriorAtr*o.AtrMultiple;
            if(!(mode switch {"Percent"=>pct,"Atr"=>scaled,"Either"=>pct||scaled,
                    _=>throw new ArgumentException("Invalid decline mode")})) return Result("NO_SETUP");
            decline=now;peak=top;drop=loss;atr=x.PriorAtr;floor=b.Low;
            support=f.Close/(1+f.SupportDistance);
        }
        var oldFloor=floor;
        floor=Math.Min(floor,b.Low);
        bool breached=f.Close<oldFloor-.25m*atr;
        bool falling=f.R3<-.0015m && f.R1<0 || breached;
        bool rsi=x.Rsi>prev.Rsi && x.Rsi>=40;
        bool ema=f.Close>f.Ema9 && f.Slope9>0;
        bool vwap=f.VwapDistance>=0 && prev.Indicators.VwapDistance<0;
        bool reclaim=f.Close>=support && prev.Indicators.Close<support;
        bool regime=x.Regime.Structure=="RECOVERY_CANDIDATE" || x.Regime.Trend.EndsWith("UPTREND");
        void Mark(bool value,string key){if(value)reasons.Add(key);}
        Mark(falling,"ContinuedSelling");Mark(b.LowerWick,"LowerWick");Mark(b.SellingEases,"SellingEases");
        Mark(b.HigherLow,"HigherLow");Mark(b.Tests>=2,"RepeatedTests");Mark(b.Compressed,"Compression");
        Mark(b.Divergence,"BullishDivergence");Mark(rsi,"RsiRecovery");Mark(ema,"EmaRecovery");
        Mark(vwap,"VwapReclaim");Mark(reclaim,"SupportReclaim");
        Mark(context.MarketConfirmation==true,"BroadMarket");Mark(context.SectorConfirmation==true,"Sector");
        Mark(regime,"RecoveryRegime");Mark(context.BidReplenishment==true,"BidReplenishment");
        Mark(context.PositiveOfi==true,"PositiveOfi");Mark(context.BuyingAbsorption==true,"BuyingAbsorptionCandidate");
        Mark(context.ShortCovering==true,"ShortCoveringCandidate");

        bool exhausted=b.LowerWick || b.SellingEases || b.Divergence;
        bool action=!falling && (b.HigherLow && exhausted || b.Forming || reclaim);
        bool tech=rsi || b.Divergence || ema || vwap;
        bool market=context.MarketConfirmation==true || context.SectorConfirmation==true;
        bool advanced=context.BidReplenishment==true || context.PositiveOfi==true ||
            context.BuyingAbsorption==true || context.ShortCovering==true;
        candidates=new(){["Price"]=action,["Technical"]=action && tech,["Market"]=action && market,
            ["Regime"]=action && regime,["Combined"]=action && tech && (market || regime || advanced || b.Forming)};
        if(breached && (warning!=null || confirmation!=null || baseConfirmed!=null))
        {
            failure=now;baseState="INVALIDATED";
            return Result("FAILED_RECOVERY");
        }
        baseRun=b.Forming && !falling?baseRun+1:0;
        weakRun=baseRun==0?weakRun+1:0;
        if(baseRun>0)
        {
            forming??=now;
            if(baseRun>=o.Persistence) baseConfirmed??=now;
            baseState=baseRun>=o.Persistence || baseState=="BASE_CONFIRMED"?"BASE_CONFIRMED":"BASE_FORMING";
        }
        else if(weakRun>=2 || breached) baseState="NONE";
        bool recovered=f.Close>=floor*(1+o.Recover);
        bounced|=recovered;
        reclaimRun=recovered && ema && !falling?reclaimRun+1:0;
        earlyRun=candidates["Combined"] && !bounced?earlyRun+1:0;
        if(reclaimRun>=o.Persistence) confirmation??=now;
        if(confirmation!=null) return Result("RECOVERY_CONFIRMED");
        if(falling) return Result("FALL_CONTINUATION");
        if(earlyRun>=o.Persistence) warning??=now;
        if(warning!=null && (action || tech)) return Result("EARLY_RECOVERY");
        if(baseState!="NONE") return Result(baseState);
        return Result(exhausted?"SELLING_EXHAUSTION":"MONITORING");
    }
}
