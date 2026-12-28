using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class TrapOptions
{
    public bool Enabled {get;set;}=true;
    public bool Live {get;set;}
    public bool SignalR {get;set;}
    public bool Archive {get;set;}
    public decimal BreachFraction {get;set;}=.0005m;
    public decimal TargetFraction {get;set;}=.0015m;
    public decimal BreachAtr {get;set;}=.5m;
    public decimal TargetAtr {get;set;}=1.5m;
    public decimal VolumeMultiple {get;set;}=1.5m;
    public int Persistence {get;set;}=2;
    public int ExpiryMinutes {get;set;}=15;
    public void Validate()
    {
        if(BreachFraction<=0 || TargetFraction<=BreachFraction || TargetFraction>=1 ||
           BreachAtr<=0 || TargetAtr<=BreachAtr || VolumeMultiple<=0 || Persistence<2 ||
           ExpiryMinutes<Persistence || ExpiryMinutes>60) throw new ArgumentException("Invalid trap thresholds");
    }
}

// One tracker per replay or live stream. An immutable snapshot is returned for each completed minute.
public sealed class BelBreakoutTrapService(TrapOptions options,MarketRegimeOptions regimes)
{
    private sealed class Track
    {
        public TrapObservation? Active;
        public int Holds,Rejects;
        public DateTimeOffset Until;
    }
    private readonly Dictionary<(string,int),Track> tracks=[];
    private DateTimeOffset? last;

    public TrapRow Observe(MovementRow row,DateTimeOffset now)
    {
        var t=row.ObservationUtc;
        if(t<=last || now<row.DecisionUtc || row.DecisionUtc<row.AvailableAtUtc || row.AvailableAtUtc<t)
            throw new ArgumentException("Duplicate, unordered or future observation");
        var x=row.Features;
        bool gap=last.HasValue && t-last!=TimeSpan.FromMinutes(1);
        last=t;
        var open=NseCalendar.Open(NseCalendar.Date(t));
        string? reason=now-t>TimeSpan.FromSeconds(regimes.FreshSeconds)?"STALE":
            t<=open || t>NseCalendar.Close(NseCalendar.Date(t))?"OUT_OF_SESSION":
            row.DataQuality!="VALID" || x?.Levels==null || x.PriorAtr<=0?row.MissingReason??"INVALID":null;
        List<TrapObservation> output=[];
        if(gap || reason!=null)
        {
            foreach(var tr in tracks.Values)
                if(tr.Active is {} a) output.Add(a with {State="UNAVAILABLE",Changed=true,
                    Reason=reason??"GAP",InvalidationUtc=now});
            tracks.Clear();
            reason??="GAP";
        }
        if(reason==null)
        {
            foreach(string mode in new[]{"Percent","Atr"})
            foreach(int sign in new[]{1,-1})
            {
                if(!tracks.TryGetValue((mode,sign),out var tr)) tracks[(mode,sign)]=tr=new();
                var e=Step(tr,mode,sign,x!,t,now);
                if(e!=null) output.Add(e);
            }
        }
        string status=reason=="WARMUP"?"INSUFFICIENT_DATA":reason!=null?"UNAVAILABLE":
            output.Count==0?"NO_BREAKOUT":output.Count==1?output[0].State:"MULTIPLE";
        return new(t,row.AvailableAtUtc,now,row.Source,reason==null?"VALID":"UNKNOWN",reason,
            x?.Indicators.Close,status,output.ToArray());
    }

    private TrapObservation? Step(Track tr,string mode,int sign,MovementInputs x,DateTimeOffset t,DateTimeOffset now)
    {
        bool up=sign>0;
        var l=x.Levels!;
        var close=x.Indicators.Close;
        var high=BelBaseFormationService.High(x);
        var low=BelBaseFormationService.Low(x);
        var a=tr.Active;
        bool first=a==null;
        string risk=up?"BULL_TRAP_RISK":"BEAR_TRAP_RISK";
        if(first)
        {
            if(t<tr.Until) return null;
            (string Name,decimal? Price)[] levels=[
                ("Opening",up?l.OpeningHigh:l.OpeningLow),
                ("PreviousSession",up?x.PreviousHigh:x.PreviousLow),
                (up?"Resistance":"Support",up?l.Resistance:l.Support)];
            decimal Breach(decimal p)=>mode=="Percent"?p*options.BreachFraction:x.PriorAtr*options.BreachAtr;
            var extreme=up?high:low;
            var level=levels.Where(v=>v.Price is decimal p && p>0 && sign*(l.PreviousClose-p)<=0 &&
                sign*(extreme-p)>=Breach(p)).OrderByDescending(v=>v.Price*sign).FirstOrDefault();
            if(level.Price is not decimal price) return null;
            var ev=Evidence(x,sign,price,now);
            a=new($"BEL-{mode}-{sign}-{t.UtcTicks}",up?"UP":"DOWN",mode,level.Name,price,
                Breach(price),mode=="Percent"?options.TargetFraction*price:options.TargetAtr*x.PriorAtr,
                x.PriorAtr,close,t,now,null,null,null,null,up?"BREAKOUT_CANDIDATE":"BREAKDOWN_CANDIDATE",
                null,true,ev,ev);
            tr.Holds=tr.Rejects=0;
        }
        var current=first?a!.Current:Evidence(x,sign,a!.Level,now);
        decimal distance=sign*(close-a.Level);
        decimal band=a.BreachDistance/2;
        bool touch=low<=a.Level+band && high>=a.Level-band;
        var retest=a.RetestUtc??(!first && touch?now:null as DateTimeOffset?);
        tr.Holds=distance>=band?tr.Holds+1:0;
        tr.Rejects=distance<=-band?tr.Rejects+1:0;
        var next=a.State;
        string? reason=null;
        DateTimeOffset? warning=a.WarningUtc,confirmed=null,invalid=null;
        if(!first && tr.Rejects>=options.Persistence)
        {
            next=up?"BULL_TRAP_CONFIRMED":"BEAR_TRAP_CONFIRMED";
            confirmed=invalid=now;
            reason=retest==null?"REJECTED":"FAILED_RETEST";
        }
        else if(!first && tr.Holds>=options.Persistence && distance>=a.TargetDistance &&
            a.BreachEvidence.RelativeVolume>=options.VolumeMultiple && current.Scores["Technical"]>=2 &&
            (!touch || l.Volume<a.BreachEvidence.Volume))
        {
            next=up?"GENUINE_BREAKOUT_CONFIRMED":"GENUINE_BREAKDOWN_CONFIRMED";
            confirmed=now;
        }
        else if(t-a.BreachUtc>=TimeSpan.FromMinutes(options.ExpiryMinutes) ||
            t==NseCalendar.Close(NseCalendar.Date(t)))
        {
            next="NO_BREAKOUT";reason="EXPIRED";invalid=now;
        }
        else if(distance<=-band || current.Scores["Combined"]<=-2 || warning!=null)
        {
            warning??=now;next=risk;
        }
        var result=a with {State=next,WarningUtc=warning,RetestUtc=retest,ConfirmationUtc=confirmed,
            InvalidationUtc=invalid,Reason=reason,Changed=first || next!=a.State || retest!=a.RetestUtc,Current=current};
        tr.Active=confirmed!=null || invalid!=null?null:result;
        if(tr.Active==null) tr.Until=t.AddMinutes(3);
        return result;
    }

    private TrapEvidence Evidence(MovementInputs x,int sign,decimal level,DateTimeOffset now)
    {
        var f=x.Indicators;
        bool up=sign>0;
        List<string> why=[];
        int Vote(bool yes,bool no,string label)
        {
            if(yes || no) why.Add((yes?"+":"-")+label);
            return yes?1:no?-1:0;
        }
        decimal wick=up?x.UpperWick:x.LowerWick;
        decimal? ratio=x.Body==0?null:wick/Math.Abs(x.Body);
        decimal? pos=up?x.ClosePosition:1-x.ClosePosition;
        int price=Vote((f.Close-level)*sign>0,(f.Close-level)*sign<=0,"Level")+
            Vote(pos>=.7m,pos<.5m,"ClosePosition")+Vote(ratio<.5m,ratio>=1,"Wick")+
            Vote(f.RelativeVolume>=options.VolumeMultiple,f.RelativeVolume<1,"Volume");
        int technical=Vote(f.VwapDistance*sign>0,f.VwapDistance*sign<0,"VWAP")+
            Vote((f.Ema9-f.Ema20)*sign>0,(f.Ema9-f.Ema20)*sign<0,"EMA")+
            Vote(f.R3*sign>0,f.R3*sign<0,"Momentum");
        int market=Vote(f.Context.Broad==(up?"BULLISH":"BEARISH"),f.Context.Broad==(up?"BEARISH":"BULLISH"),"Market")+
            Vote(f.Context.Sector==(up?"RISING":"FALLING"),f.Context.Sector==(up?"FALLING":"RISING"),"Sector");
        int regime=Vote(x.Regime.Trend.EndsWith(up?"UPTREND":"DOWNTREND"),
            x.Regime.Trend.EndsWith(up?"DOWNTREND":"UPTREND"),"Trend");
        if(f.Context.Alignment=="DIVERGENT") why.Add("SectorDivergence");
        var extras=BelMovementService.Fresh(x.Advanced,now,regimes.FreshSeconds);
        var micro=extras?.Micro;
        var liquidity=micro?.Liquidity is {DataQuality:LiquidityQuality.VALID} valid?valid:null;
        var side=up?liquidity?.Snapshot.Ask:liquidity?.Snapshot.Bid;
        var absorption=up?liquidity?.Selling:liquidity?.Buying;
        bool? absorbs=absorption==null?null:absorption.Classification.EndsWith("ABSORPTION_CANDIDATE") ||
            absorption.Classification.EndsWith("ABSORPTION_STRENGTHENING");
        var future=extras?.Derivatives?.Futures.Current;
        var positioning=future?.Quality is {FreshQuote:true,FreshTrade:true,FreshOI:true}?future.Positioning.Classification:null;
        var obi=micro?.Obi5;
        var ofi=micro?.Flow?.NormalizedOfi;
        int advanced=Vote(obi*sign>0,obi*sign<0,"OBI")+Vote(ofi*sign>0,ofi*sign<0,"OFI")+
            Vote(side?.Disappeared>0,false,"DepthLoss")+Vote(false,side?.Replenishment.Persistent==true,"Refill")+
            Vote(false,absorbs==true,"AbsorptionCandidate")+
            Vote(positioning==(up?"LONG_BUILDUP_CANDIDATE":"SHORT_BUILDUP_CANDIDATE"),
                positioning==(up?"SHORT_BUILDUP_CANDIDATE":"LONG_BUILDUP_CANDIDATE"),"Futures");
        return new(x.Levels!.Volume,f.RelativeVolume,ratio,x.ClosePosition,obi,ofi,side?.Disappeared,absorbs,
            side?.Replenishment.Persistent,positioning,why.ToArray(),new(){
                ["Price"]=price,["Technical"]=technical,["Market"]=market,["Regime"]=regime,
                ["Combined"]=price+technical+market+regime+advanced});
    }
}
