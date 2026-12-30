using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class FeatureOptions
{
    public bool Enabled {get;set;}=true;
    public bool Live {get;set;}
    public bool Archive {get;set;}
}

public static class BelFeatureSchema
{
    // name:unit[:type]. Numeric columns use a single Parquet double contract.
    public static readonly FeatureField[] Fields=Build();
    private static FeatureField[] Build()
    {
        List<FeatureField> fields=[];
        void Group(string profile,string source,string spec)
        {
            foreach(var field in spec.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                var s=field.Split(':');
                fields.Add(new(s[0],s.Length==3?s[2]:"float64",s[1],source,profile,BelFeatureRow.Version));
            }
        }
        Group("A","Minute","open:INR high:INR low:INR close:INR volume:shares body:INR upperWick:INR lowerWick:INR closePosition:ratio streak:bars "+
            "r1:ratio r3:ratio r5:ratio r15:ratio r30:ratio acceleration:ratio ema9:INR ema20:INR ema50:INR rsi:points adx:points plusDI:points minusDI:points "+
            "vwapDistance:ratio vwapSlope:INR atr:INR priorAtr:INR natr:ratio atrPercentile:percent realizedVol:ratio bandwidth:ratio expansion:ratio compression:ratio "+
            "relativeVolume:ratio clockVolume:ratio volumeChange:shares supportDistance:ratio resistanceDistance:ratio previousHigh:INR previousLow:INR minute:minutes weekday:day");
        Group("A","Completed5","open5:INR high5:INR low5:INR close5:INR volume5:shares blockReturn:ratio");
        Group("B","Index5","vsNifty:ratio vsBank:ratio vsPse:ratio vsDefence:ratio broad:state:string sector:state:string alignment:state:string");
        Group("C","Regime","trend:state:string volatility:state:string structure:state:string trendMinutes:minutes transitionCount:count");
        Group("C","Movement","fallScore:points riseScore:points fallStage:state:string riseStage:state:string");
        Group("C","Recovery","recoveryState:state:string baseState:state:string drawdown:ratio rebound:ratio");
        Group("C","Traps","upPercent:state:string downPercent:state:string upAtr:state:string downAtr:state:string");
        Group("D","Book","obi1:ratio obi3:ratio obi5:ratio weightedObi:ratio spread:INR micropriceDeviation:INR");
        Group("D","Flow","ofi:shares normalizedOfi:ratio ofiAcceleration:rate");
        Group("D","Liquidity","bidLoss:levels askLoss:levels bidRefill:shares askRefill:shares liquidityState:state:string buyAbsorption:state:string sellAbsorption:state:string");
        Group("E","Futures","basis:INR basisChange:INR futuresReturn:percent openInterest:contracts oiChange:contracts positioning:state:string");
        Group("E","Options","pcr:ratio callOi:contracts putOi:contracts atmIv:provider ivChange:provider skew:provider");
        Group("F","Diagnostics","z:standard robustZ:standard ewZ:standard positiveCusum:standard negativeCusum:standard supportTests:count resistanceTests:count");
        return fields.ToArray();
    }
    public static Dictionary<string,string[]> Profiles=>new[]{"A","B","C","D","E","F"}.ToDictionary(p=>p,
        p=>Fields.Where(f=>string.CompareOrdinal(f.Profile,p)<=0).Select(f=>f.Name).ToArray());
}

public sealed class BelV2FeatureService(BelMovementService movements,RecoveryOptions recovery,TrapOptions traps,
    BelBaseFormationService bases,MarketRegimeOptions regimes,FeatureOptions options)
{
    public async Task<BelFeatureRow[]> History(DateTimeOffset? at,CancellationToken ct)
    {
        if(!options.Enabled) return [];
        var rec=new BelRecoveryDetectionService(recovery,bases,regimes);
        var trap=new BelBreakoutTrapService(traps,regimes);
        return (await movements.History(at,ct)).Select(r=>Build(r,
            recovery.Enabled?rec.Observe(r,r.DecisionUtc):null,traps.Enabled?trap.Observe(r,r.DecisionUtc):null,
            r.DecisionUtc,regimes.FreshSeconds)).ToArray();
    }

    public static BelFeatureRow Build(MovementRow r,RecoveryRow? rec,TrapRow? trap,DateTimeOffset decision,int freshness)
    {
        var t=r.ObservationUtc;
        var day=NseCalendar.Date(t);
        var open=NseCalendar.Open(day);
        var elapsed=t-open;
        bool historical=r.Source=="SQL_CLOSE_PROXY";
        BelFeatureRow Empty(string reason)=>new(t,r.AvailableAtUtc,decision,decision,r.Source,"UNAVAILABLE",reason,[],[],[],null,null,false,[]);
        if(t.Offset!=TimeSpan.Zero || elapsed.Ticks%TimeSpan.TicksPerMinute!=0 || elapsed.TotalMinutes <1 || !NseCalendar.Contains(t.AddMinutes(-1),"BEL",1) ||
            decision<r.DecisionUtc || r.AvailableAtUtc>r.DecisionUtc || r.AvailableAtUtc<t ||
            (decision-t).TotalSeconds>freshness || (historical && decision!=t)) return Empty("CLOCK");
        if(r.DataQuality!="VALID" || r.Features is not {Levels: {} levels,Block: {} block} x)
            return Empty(r.MissingReason??"MISSING_MINUTE");
        var f=x.Indicators;
        var end=open.AddMinutes((int)elapsed.TotalMinutes/5*5);
        if(block.End!=end || end>decision || f.Context.EndUtc!=end) return Empty("BLOCK_CLOCK");
        bool Valid(DateTimeOffset stamp,DateTimeOffset available)=>stamp>=open && stamp<=available &&
            available<=decision && (decision-stamp).TotalSeconds<=freshness;
        if(rec!=null && (rec.ObservationUtc!=t || rec.DecisionUtc>decision || rec.AvailableAtUtc>decision ||
            rec.Source!=r.Source || rec.DataQuality!="VALID")) rec=null;
        if(trap!=null && (trap.ObservationUtc!=t || trap.DecisionUtc>decision || trap.AvailableAtUtc>decision ||
            trap.Source!=r.Source || trap.DataQuality!="VALID" || trap.Events.Any(e=>e.BreachUtc>t || e.DetectedUtc>decision ||
            e.WarningUtc>decision || e.ConfirmationUtc>decision || e.RetestUtc>decision || e.InvalidationUtc>decision))) trap=null;
        var extras=historical?null:BelMovementService.Fresh(x.Advanced,decision,freshness);
        var m=extras?.Micro;
        if(m!=null && !Valid(m.ExchangeTimestampUtc,m.AvailableAtUtc)) m=null;
        var flow=m?.Flow;
        if(flow!=null && (flow.ExchangeTimestampUtc!=m!.ExchangeTimestampUtc || flow.ReceivedTimestampUtc>m.AvailableAtUtc ||
            flow.PreviousExchangeTimestampUtc<open)) flow=null;
        var liq=m?.Liquidity;
        if(liq!=null && (liq.DataQuality!=LiquidityQuality.VALID || liq.Snapshot.ExchangeTimestampUtc!=m!.ExchangeTimestampUtc ||
            liq.Snapshot.AvailableAtUtc>m.AvailableAtUtc)) liq=null;
        var d=extras?.Derivatives;
        bool Quote(DerivativeQuote? q)=>q!=null && q.AvailableAtUtc<=d!.DecisionUtc &&
            q.ReceivedTimestampUtc<=q.AvailableAtUtc && Valid(q.ExchangeTimestampUtc,q.AvailableAtUtc);
        var future=d?.Futures.Current;
        if(future==null || !future.Quality.FreshQuote || !Quote(future.Quote) || !Quote(d?.Spot)) future=null;
        var chain=d?.Options.OrderBy(o=>o.Chain.Expiry).FirstOrDefault(o=>o.Chain.Expiry>=day && o.Chain.SpotFresh &&
            o.Chain.Contracts.All(c=>c.Quality?.FreshQuote==true && Quote(c.Quote) &&
                (c.Greeks?.ImpliedVolatility is not {} v || Valid(v.ExchangeTimestampUtc,v.AvailableAtUtc) &&
                    v.AvailableAtUtc<=d!.DecisionUtc)));
        Dictionary<string,FeatureClock> clocks=[];
        Dictionary<string,string> missing=[];
        List<object?> values=[];
        void Group(string key,DateTimeOffset? obs,DateTimeOffset? available,params object?[] data)
        {
            bool absent=obs==null || available==null;
            string? why=absent?"SOURCE_UNAVAILABLE":null;
            int count=0;
            foreach(var value in data)
            {
                var field=BelFeatureSchema.Fields[values.Count];
                if(field.Source!=key) throw new InvalidOperationException("Feature order mismatch");
                if(absent || value==null) missing[field.Name]=why??"UNDEFINED_OR_MISSING_INPUT";
                else count++;
                values.Add(absent?null:value);
            }
            clocks[key]=new(obs,available,(decision-obs)?.TotalSeconds,count==0?"MISSING":count<data.Length?"PARTIAL":"VALID",
                count==0?why??"UNDEFINED_OR_MISSING_INPUT":null);
        }
        Group("Minute",t,r.DecisionUtc,f.Close-x.Body,BelBaseFormationService.High(x),BelBaseFormationService.Low(x),
            f.Close,levels.Volume,x.Body,x.UpperWick,x.LowerWick,x.ClosePosition,x.Streak,
            f.R1,f.R3,f.R5,f.R15,f.R30,x.Acceleration,f.Ema9,f.Ema20,f.LongEma,x.Rsi,f.Adx,f.PlusDI,f.MinusDI,
            f.VwapDistance,f.VwapSlope,f.Atr,x.PriorAtr,f.Natr,f.AtrPercentile,f.RealizedVolatility,f.Bandwidth,
            f.Expansion,f.Compression,f.RelativeVolume,x.ClockVolume,x.VolumeChange,f.SupportDistance,f.ResistanceDistance,
            x.PreviousHigh,x.PreviousLow,elapsed.TotalMinutes,(int)day.DayOfWeek);
        var blockAvailable=historical?end:r.DecisionUtc;
        Group("Completed5",end,blockAvailable,block.Open,block.High,block.Low,block.Close,block.Volume,block.Close/block.Open-1);
        var rs=f.Context.RelativeStrength;
        Group("Index5",end,blockAvailable,rs.GetValueOrDefault("NIFTY"),rs.GetValueOrDefault("BANKNIFTY"),
            rs.GetValueOrDefault("PSE"),rs.GetValueOrDefault("DEFENCE"),f.Context.Broad,f.Context.Sector,f.Context.Alignment);
        Group("Regime",t,r.DecisionUtc,x.Regime.Trend,x.Regime.Volatility,x.Regime.Structure,x.TrendMinutes,x.Transitions.Length);
        Group("Movement",t,r.DecisionUtc,r.Fall.Score,r.Rise.Score,r.Fall.Stage,r.Rise.Stage);
        Group("Recovery",rec?.ObservationUtc,rec?.DecisionUtc,rec?.State,rec?.BaseState,rec?.Decline,rec?.Recovery);
        string? State(string side,string mode)=>trap==null?null:trap.Events.FirstOrDefault(e=>e.Direction==side && e.Mode==mode)?.State??"NO_BREAKOUT";
        Group("Traps",trap?.ObservationUtc,trap?.DecisionUtc,State("UP","Percent"),State("DOWN","Percent"),State("UP","Atr"),State("DOWN","Atr"));
        Group("Book",m?.ExchangeTimestampUtc,m?.AvailableAtUtc,m?.Book?.Obi1,m?.Book?.Obi3,m?.Obi5,
            m?.Book?.WeightedImbalance,m?.Book?.Spread,m?.Book?.MicropriceDeviation);
        Group("Flow",flow?.ExchangeTimestampUtc,flow==null?null:m?.AvailableAtUtc,flow?.Flow.RawOfi,
            flow?.NormalizedOfi,flow?.Dynamics.Acceleration);
        Group("Liquidity",liq?.Snapshot.ExchangeTimestampUtc,liq?.Snapshot.AvailableAtUtc,liq?.Snapshot.Bid.Disappeared,
            liq?.Snapshot.Ask.Disappeared,liq?.Snapshot.Bid.Replenishment.Quantity,liq?.Snapshot.Ask.Replenishment.Quantity,
            liq?.Classification.ToString(),liq?.Buying.Classification,liq?.Selling.Classification);
        bool oi=future?.Quality.FreshOI==true;
        Group("Futures",future?.Quote.ExchangeTimestampUtc,future==null?null:d?.DecisionUtc,d?.Futures.Basis,
            d?.Futures.BasisChange,future?.Positioning.ReturnPercent,oi?future?.Quote.OpenInterest:null,
            oi?future?.Positioning.OI.Change:null,oi?future?.Positioning.Classification:null);
        bool allOi=chain?.Chain.Contracts.All(c=>c.Quality?.FreshOI==true)==true;
        var iv=chain?.Volatility.Status=="AVAILABLE"?chain.Volatility:null;
        Group("Options",chain?.Chain.Contracts.Max(c=>c.Quote!.ExchangeTimestampUtc),chain==null?null:d?.DecisionUtc,
            allOi?chain?.Positioning.PcrOI:null,allOi?chain?.Positioning.Calls.TotalOI:null,
            allOi?chain?.Positioning.Puts.TotalOI:null,iv?.AtmIV,iv?.Change,iv?.Skew);
        Group("Diagnostics",t,r.DecisionUtc,x.Z,x.RobustZ,x.EwZ,x.PositiveCusum,x.NegativeCusum,x.SupportTests,x.ResistanceTests);
        if(values.Count!=BelFeatureSchema.Fields.Length) throw new InvalidOperationException("Incomplete feature vector");
        return new(t,r.AvailableAtUtc,decision,decision,r.Source,"VALID",null,values.ToArray(),clocks,missing,
            rec?.EventId,rec?.Floor,rec?.FailedUtc!=null,trap?.Events.Where(e=>e.BreachUtc==t).ToArray()??[]);
    }
}
