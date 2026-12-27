using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class MovementOptions
{
    public bool Enabled {get;set;}=true;
    public bool Live {get;set;}
    public bool SignalR {get;set;}
    public bool Archive {get;set;}
    public int Watch {get;set;}=3;
    public int Warning {get;set;}=5;
    public int Strong {get;set;}=7;
    public int Persistence {get;set;}=2;
    public int Cooldown {get;set;}=3;
    public int ExpireMinutes {get;set;}=10;
    public decimal Move {get;set;}=.0015m;
    public decimal Confirm {get;set;}=.003m;
    public decimal Volume {get;set;}=1.5m;
    public double Anomaly {get;set;}=2;
    public void Validate()
    {
        if(Watch<1 || Warning<=Watch || Strong<=Warning || Persistence is <1 or >10 ||
           Cooldown is <0 or >60 || ExpireMinutes is <1 or >60 || Move<=0 || Confirm<=Move ||
           Confirm>=1 || Volume<=0 || !double.IsFinite(Anomaly) || Anomaly<=0)
            throw new ArgumentException("Invalid movement research settings");
    }
}

public sealed class BelSuddenFallCalculator(MovementOptions options):MovementCalculator(options,-1);
public sealed class BelSuddenRiseCalculator(MovementOptions options):MovementCalculator(options,1);
public sealed class BelSuddenFallV2Service(BelSuddenFallCalculator calculator):MovementTracker(calculator);
public sealed class BelSuddenRiseV2Service(BelSuddenRiseCalculator calculator):MovementTracker(calculator);

public abstract class MovementCalculator(MovementOptions options,int sign)
{
    public MovementOptions Settings=>options;
    public string Direction=>sign>0?"RISE":"FALL";
    public MovementSignal Score(MovementInputs? x,string? missing)
    {
        MovementSignal Result(string stage,int score=0,int price=0,int market=0,int regime=0,
            string[]? reasons=null,string[]? conflicts=null)=>new(Direction,stage,score,price,market,regime,
                reasons??[],conflicts??[],"IDLE",null,false,null,null,null);
        if(x==null) return Result(missing=="WARMUP"?"INSUFFICIENT_DATA":"UNAVAILABLE");
        var f=x.Indicators;
        bool up=sign>0;
        List<string> hit=[],against=[];
        void Add(bool ok,string key){if(ok)hit.Add(key);}
        Add(f.R1*sign>0 && x.Acceleration*sign>0,"AcceleratingReturn");
        Add(sign*f.R3>0,"Momentum3");
        Add(f.RelativeVolume>=options.Volume && x.VolumeChange>0,"VolumeSurge");
        Add(f.VwapDistance*sign>0,"VWAPSide");
        Add(f.VwapSlope*sign>0,"VWAPSlope");
        Add(up?x.ResistanceTests>=2 && f.ResistanceDistance is >=-.001m and <=0:
            x.SupportTests>=2 && f.SupportDistance is >=0 and <=.001m,up?"ResistanceWeakening":"SupportWeakening");
        Add(up?f.HigherHigh && f.HigherLow:f.LowerHigh && f.LowerLow,"AlignedExtrema");
        Add(x.Z*sign>=options.Anomaly || x.RobustZ*sign>=options.Anomaly ||
            x.EwZ*sign>=options.Anomaly || (up?x.PositiveCusum:x.NegativeCusum)>=5,"AbnormalReturn");
        Add(x.CompressedBeforeExpansion && f.R1*sign>0,"RangeRelease");
        if(f.R3*sign<0) against.Add("OpposingMomentum");
        if(f.VwapDistance*sign<0) against.Add("OpposingVWAP");
        int price=hit.Count;
        Add(f.Context.Broad==(up?"BULLISH":"BEARISH"),"BroadConfirmation");
        Add(f.Context.Sector==(up?"RISING":"FALLING"),"SectorConfirmation");
        if(f.Context.Broad==(up?"BEARISH":"BULLISH")) against.Add("MarketAgainst");
        int market=hit.Count;
        Add(x.Regime.Trend.EndsWith(up?"UPTREND":"DOWNTREND"),"TrendAligned");
        if(x.Regime.Trend.EndsWith(up?"DOWNTREND":"UPTREND")) against.Add("TrendAgainst");
        int regime=hit.Count;
        var micro=x.Advanced?.Micro;
        var liq=micro?.Liquidity is {DataQuality:LiquidityQuality.VALID} valid?valid:null;
        Add(micro?.Flow?.Dynamics.Acceleration*sign>0,"OFIAcceleration");
        Add(micro?.Flow?.Dynamics.MicropriceDirection*sign>0,"Microprice");
        Add((up?liq?.Snapshot.Ask:liq?.Snapshot.Bid)?.Disappeared>0,"LiquidityLoss");
        Add(liq?.Snapshot.Spread.ExpansionRatio>1.5m,"SpreadExpansion");
        var future=x.Advanced?.Derivatives?.Futures.Current;
        if(future?.Quality is {FreshOI:true,FreshTrade:true,FreshQuote:true})
            Add(up?future.Positioning.Classification is "SHORT_COVERING_CANDIDATE" or "LONG_BUILDUP_CANDIDATE":
                future.Positioning.Classification=="SHORT_BUILDUP_CANDIDATE","FuturesAligned");
        int score=hit.Count;
        bool broken=up?f.ResistanceDistance>0:f.SupportDistance<0;
        if(broken) hit.Add(up?"ResistanceBreakout":"SupportBreakdown");
        if(up?x.OpeningBreakout:x.OpeningBreakdown) hit.Add("OutsideOpeningRange");
        var stage=sign*f.R3>=options.Confirm?Direction+"_CONFIRMED":
            sign*f.R1>=options.Move || broken?Direction+"_IN_PROGRESS":
            score>=options.Strong?"STRONG_"+Direction+"_WARNING":
            score>=options.Warning?"EARLY_"+Direction+"_WARNING":score>=options.Watch?"WATCH":"NORMAL";
        return Result(stage,score,price,market,regime,hit.ToArray(),against.ToArray());
    }
}

// One bounded state per direction and stream. No trade or probability is produced.
public abstract class MovementTracker(MovementCalculator calculator)
{
    private DateTimeOffset? last,created,detected,confirmed,start;
    private DateTimeOffset cooldown;
    private int streak;
    private string state="IDLE";
    private string? id;
    public MovementSignal Observe(DateTimeOffset t,DateTimeOffset now,MovementInputs? input,string? reason)
    {
        if(now<t || t<=last) throw new ArgumentException("Invalid movement clock");
        var o=calculator.Settings;
        var s=calculator.Score(input,reason);
        bool gap=last.HasValue && t-last!=TimeSpan.FromMinutes(1);
        last=t;
        string prior=state;
        if(gap || input==null)
        {
            streak=0;cooldown=default;
            state=id==null?"IDLE":"INVALIDATED";
        }
        else
        {
            bool active=s.Stage.EndsWith("_IN_PROGRESS"),done=s.Stage.EndsWith("_CONFIRMED");
            streak=s.Stage.EndsWith("_WARNING")?streak+1:0;
            if(done || active)
            {
                detected??=now;
                if(done) confirmed??=now;
                state=confirmed!=null?"CONFIRMED":"ACTIVE";
            }
            else if(detected!=null) state="RESOLVED";
            else if(start!=null && now-start>=TimeSpan.FromMinutes(o.ExpireMinutes)) state="EXPIRED";
            else if(now>=cooldown && streak>=o.Persistence){created??=now;state="WARNING";}
            else if(created!=null && s.Score>=o.Warning-1) state="WARNING";
            else if(created!=null) state="EXPIRED";
            else if(s.Score>=o.Watch && now>=cooldown) state="WATCH";
            else state=id==null?"IDLE":"EXPIRED";
            if(state!="IDLE" && id==null){id=$"BEL-{s.Direction}-{t.UtcTicks}";start=now;}
        }
        if(t==NseCalendar.Open(NseCalendar.Date(t)).AddMinutes(375) && state is "WARNING" or "WATCH")
            state="EXPIRED";
        var row=s with {EventId=id,EventState=state,Changed=state!=prior,WarningCreatedUtc=created,
            DetectedUtc=detected,ConfirmedUtc=confirmed};
        if(state is "EXPIRED" or "RESOLVED" or "INVALIDATED")
        {
            if(state!="INVALIDATED" && (created!=null || detected!=null)) cooldown=now.AddMinutes(o.Cooldown);
            id=null;start=created=detected=confirmed=null;streak=0;state="IDLE";
        }
        return row;
    }
}
