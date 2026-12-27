using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class MarketRegimeOptions
{
    public bool Enabled {get;set;}=true;
    public bool Historical {get;set;}=true;
    public bool Live {get;set;}
    public bool SignalR {get;set;}
    public bool Archive {get;set;}
    public int LongPeriod {get;set;}=50;
    public int DmiPeriod {get;set;}=14;
    public int BandPeriod {get;set;}=20;
    public int ReferencePeriod {get;set;}=30;
    public int MinimumObservations {get;set;}=51;
    public int Persistence {get;set;}=2;
    public int FreshSeconds {get;set;}=5;
    public int PublishSeconds {get;set;}=5;
    public decimal StrongAdx {get;set;}=25;
    public decimal WeakAdx {get;set;}=16;
    public decimal TrendGap {get;set;}=.0002m;
    public decimal Hysteresis {get;set;}=.2m;
    public decimal Low {get;set;}=20;
    public decimal High {get;set;}=80;
    public decimal Extreme {get;set;}=97;
    public decimal Shock {get;set;}=3;
    public decimal Fall {get;set;}=.003m;
    public int Warmup=>new[]{MinimumObservations,LongPeriod+1,DmiPeriod*2+1,BandPeriod+1,ReferencePeriod+21,31}.Max();
    public void Validate()
    {
        if(new[]{LongPeriod,DmiPeriod,BandPeriod,ReferencePeriod,MinimumObservations}.Any(x=>x is <2 or >375) ||
           Warmup>375 || Persistence is <1 or >30 || FreshSeconds is <1 or >60 || PublishSeconds is <1 or >300 ||
           StrongAdx<=WeakAdx || StrongAdx>100 || WeakAdx<0 || TrendGap is <=0 or >=1 || Hysteresis is <0 or >=1 ||
           Low<0 || High<=Low || Extreme<=High || Extreme>100 || Shock<=1 || Fall is <=0 or >=1)
            throw new ArgumentException("Invalid BEL regime options.");
    }
}

public sealed class BelRegimeTransitionService(MarketRegimeOptions o)
{
    private sealed class Track
    {
        internal string Value="UNKNOWN",Pending="";
        internal DateTimeOffset Since,First;
        internal int Count;
    }
    private readonly Dictionary<string,Track> tracks=[];
    public RegimeState State {get;private set;}=RegimeState.Unknown;
    private DateTimeOffset? last;
    public (RegimeState State,RegimeTransition[] Changes) Observe(DateTimeOffset t,RegimeState candidate,string[] evidence)
    {
        if(t<=last) throw new ArgumentException("Non-monotonic regime observation.");
        if(t-last!=TimeSpan.FromMinutes(1)) {tracks.Clear();State=RegimeState.Unknown;}
        last=t;
        List<RegimeTransition> changes=[];
        string Step(string dimension,string next)
        {
            if(!tracks.TryGetValue(dimension,out var s)) tracks[dimension]=s=new();
            if(next=="UNKNOWN"){tracks.Remove(dimension);return next;}
            if(next==s.Value){s.Count=0;return next;}
            if(next!=s.Pending || s.Count==0){s.First=t;s.Pending=next;s.Count=0;}
            if(++s.Count<o.Persistence) return s.Value;
            if(s.Value!="UNKNOWN")
            {
                string name=(s.Value,next) switch {
                    ("STRONG_UPTREND" or "WEAK_UPTREND","SIDEWAYS")=>"UPTREND_TO_SIDEWAYS",
                    ("SIDEWAYS","STRONG_DOWNTREND" or "WEAK_DOWNTREND")=>"SIDEWAYS_TO_DOWNTREND",
                    (_,"POST_FALL_CONSOLIDATION") when State.Trend.EndsWith("DOWNTREND")=>"DOWNTREND_TO_CONSOLIDATION",
                    ("POST_FALL_CONSOLIDATION","RECOVERY_CANDIDATE")=>"CONSOLIDATION_TO_RECOVERY",
                    ("LOW_VOLATILITY","HIGH_VOLATILITY" or "EXTREME_VOLATILITY")=>"LOW_TO_HIGH_VOLATILITY",
                    (_,"MARKET_SHOCK") when State.Volatility=="NORMAL_VOLATILITY"=>"NORMAL_TO_MARKET_SHOCK",
                    _=>s.Value+"_TO_"+next
                };
                changes.Add(new(name,dimension,s.Value,next,s.First,t,t-s.Since,evidence,"VALID"));
            }
            s.Since=t;s.Count=0;return s.Value=next;
        }
        State=new(Step("Trend",candidate.Trend),Step("Volatility",candidate.Volatility),Step("Structure",candidate.Structure));
        return (State,changes.ToArray());
    }
}
