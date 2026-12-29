using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelMovementService(IMarketCandleRepository repo,BelMarketRegimeService regimes,
    BelSuddenFallCalculator fall,BelSuddenRiseCalculator rise,NseCalendar calendar,
    TimeProvider clock,MovementOptions settings,MarketRegimeOptions regimeOptions)
{
    public async Task<MovementRow[]> History(DateTimeOffset? cutoff,CancellationToken ct,
        BelMarketRegimeResult? current=null,BelSuddenFallV2Service? down=null,BelSuddenRiseV2Service? up=null)
    {
        if(!settings.Enabled) return [];
        var states=await regimes.History(cutoff,ct,current!=null);
        if(states.Length==0) return [];
        if(current!=null)
        {
            if(states[^1].TimestampUtc!=current.TimestampUtc) return [];
            states[^1]=current;
        }
        var day=NseCalendar.Date(states[0].TimestampUtc);
        var open=NseCalendar.Open(day);
        var referenceStart=new DateTimeOffset(day.AddDays(-14).ToDateTime(TimeOnly.MinValue),TimeSpan.FromMinutes(330)).ToUniversalTime();
        var rows=await repo.GetAsync("BEL",CandleInterval.OneMinute,referenceStart,states[^1].TimestampUtc.AddMinutes(-1),ct);
        var bars=rows.Where(b=>b.StartUtc>=open && NseCalendar.Contains(b.StartUtc,"BEL",1)).OrderBy(b=>b.StartUtc).ToArray();
        var prior=PriorSessions(rows,day,calendar);
        var previous=calendar.Previous(day);
        var features=Calculate(states,bars,previous is {} prev ? prior.GetValueOrDefault(prev) : null,prior.Values.ToArray());
        down??=new(fall);up??=new(rise);
        List<MovementRow> output=[];
        for(int i=current==null?0:states.Length-1;i<states.Length;i++)
        {
            var r=states[i];var t=r.TimestampUtc;
            var now=current==null?t:clock.GetUtcNow();
            var f=features[i];
            if(current!=null)
            {
                if(now-t>TimeSpan.FromSeconds(regimeOptions.FreshSeconds)) throw new InvalidOperationException("Stale movement");
                if(f!=null) f=f with {Advanced=Fresh(f.Advanced,now,regimeOptions.FreshSeconds)};
            }
            var missing=f==null?r.MissingReason??"WARMUP":null;
            var availability=new Dictionary<string,bool>(r.Availability){
                ["ClockVolume"]=f?.ClockVolume!=null,["PreviousSession"]=f?.PreviousHigh!=null};
            if(f?.Advanced?.Micro==null) availability["OBI"]=availability["OFI"]=availability["Liquidity"]=false;
            if(f?.Advanced?.Derivatives==null)
                availability["Futures"]=availability["OI"]=availability["PCR"]=availability["IV"]=false;
            if(f?.Advanced?.Derivatives is {} chain)
            {
                availability["PCR"]=chain.Options.Any(c=>c.Positioning.PcrOI!=null);
                availability["IV"]=chain.Options.Any(c=>c.Volatility.Status=="AVAILABLE");
            }
            output.Add(new(t,r.AvailableAtUtc,now,r.Source,f==null?"UNKNOWN":r.DataQuality,missing,
                availability,f,down.Observe(t,now,f,missing),up.Observe(t,now,f,missing)));
        }
        return output.ToArray();
    }

    public static RegimeExtras? Fresh(RegimeExtras? extras,DateTimeOffset now,int seconds)
    {
        if(extras==null) return null;
        bool Valid(DateTimeOffset t)=>t<=now && (now-t).TotalSeconds<=seconds;
        bool Invalid(DerivativeQuote? q)=>q!=null && (!Valid(q.ExchangeTimestampUtc) || q.AvailableAtUtc>now);
        var m=extras.Micro;
        if(m!=null && (!Valid(m.ExchangeTimestampUtc) || m.AvailableAtUtc>now ||
           m.Flow?.ReceivedTimestampUtc>now || m.Liquidity?.Snapshot.AvailableAtUtc>now)) m=null;
        var d=extras.Derivatives;
        if(d!=null && (!Valid(d.DecisionUtc) || Invalid(d.Spot) || Invalid(d.Futures.Current?.Quote)
            || Invalid(d.Futures.Next?.Quote))) d=null;
        if(d!=null) d=d with {Options=d.Options.Where(x=>x.Chain.ExpectedLegs>0 &&
            x.Chain.FreshLegs==x.Chain.ExpectedLegs && x.Chain.Contracts.Length==x.Chain.ExpectedLegs &&
            x.Chain.Contracts.All(c=>c.Quote!=null && !Invalid(c.Quote))).ToArray()};
        return new(m,d);
    }

    private static double Median(double[] x)
    {
        var a=x.Order().ToArray();
        return (a[(a.Length-1)/2]+a[a.Length/2])/2;
    }

    public static Dictionary<DateOnly,MarketCandle[]> PriorSessions(IEnumerable<MarketCandle> rows,DateOnly day,NseCalendar calendar)
    {
        var open=NseCalendar.Open(day);
        return rows.Where(b=>b.Symbol=="BEL" && b.Interval==CandleInterval.OneMinute && b.StartUtc.Offset==TimeSpan.Zero &&
            b.StartUtc<open && NseCalendar.Contains(b.StartUtc,"BEL",1) && ObservationReport.Eligible(b))
            .GroupBy(b=>NseCalendar.Date(b.StartUtc)).Where(g=>calendar.IsTradingDay(g.Key) &&
            g.Select(b=>b.StartUtc).Order().SequenceEqual(HistoricalCandleBackfillService.ExpectedStarts("BEL",CandleInterval.OneMinute,g.Key,g.Key)))
            .ToDictionary(g=>g.Key,g=>g.OrderBy(b=>b.StartUtc).ToArray());
    }

    public static MovementInputs?[] Calculate(BelMarketRegimeResult[] states,MarketCandle[] bars,
        MarketCandle[]? previous,MarketCandle[][] references)
    {
        var output=new MovementInputs?[states.Length];
        int n=0;
        while(n<states.Length && n<bars.Length && bars[n].EndTimeUtc==states[n].TimestampUtc &&
            ObservationReport.Eligible(bars[n]) && bars[n].Volume%1==0 &&
            bars[n].Low<=Math.Min(bars[n].Open,bars[n].Close) && bars[n].High>=Math.Max(bars[n].Open,bars[n].Close) &&
            states[n].MissingReason!="GAP_OR_INVALID_SESSION_PREFIX" && states[n].MissingReason!="SPLIT_WINDOW_REQUIRES_RESET") n++;
        if(n==0) return output;
        var snap=BelPressureEngine.Snapshots(bars[..n]).ToArray();
        int streak=0,duration=0;
        double mean=0,varE=0,pos=0,neg=0;
        double[] returns=new double[n];
        var clockReferences=references.Select(history=>history.ToDictionary(b=>b.StartUtc.TimeOfDay,b=>b.Volume)).ToArray();
        for(int i=0;i<n;i++)
        {
            var b=bars[i];var r=states[i];
            int side=Math.Sign(b.Close-b.Open);
            streak=side*(Math.Sign(streak)==side?Math.Abs(streak)+1:1);
            duration=r.Regime.Trend=="UNKNOWN"?0:i>0 && states[i-1].Regime.Trend==r.Regime.Trend?duration+1:1;
            if(i==0) continue;
            double y=returns[i]=(double)(b.Close/bars[i-1].Close-1);
            double delta=y-mean;
            double? ew=varE>0?delta/Math.Sqrt(varE):null;
            mean+=.1*delta;varE=.9*(varE+.1*delta*delta);
            if(i<31) continue;
            var recent=returns[(i-30)..i];
            double avg=recent.Average(),sd=Math.Sqrt(recent.Average(v=>(v-avg)*(v-avg)));
            double med=Median(recent),mad=Median(recent.Select(v=>Math.Abs(v-med)).ToArray());
            double? z=sd>0?(y-avg)/sd:null;
            pos=z.HasValue?Math.Max(0,pos+z.Value-.5):0;
            neg=z.HasValue?Math.Max(0,neg-z.Value-.5):0;
            if(r.Features is {} f && snap[i] is {} s && snap[i-1] is {Atr:>0} p)
            {
                var prev=bars[i-1];
                var a=f.R1-(prev.Close/bars[i-2].Close-1);
                var levels=bars[(i-10)..i];
                var opening=bars[..15];
                int blockEnd=(i+1)/5*5;
                var block=bars[(blockEnd-5)..blockEnd];
                // Match exchange clock, even across different openings and different session lengths.
                var sameClock=clockReferences.Select(history=>history.GetValueOrDefault(b.StartUtc.TimeOfDay)).Where(v=>v.HasValue).ToArray();
                decimal? volume=sameClock.Length>=2?sameClock.Average():null;
                output[i]=new(f,p.Atr,s.Rsi,b.Close-b.Open,b.High-Math.Max(b.Open,b.Close),
                    Math.Min(b.Open,b.Close)-b.Low,b.High>b.Low?(b.Close-b.Low)/(b.High-b.Low):null,
                    streak,a,a*prev.Close/p.Atr,(b.Volume-prev.Volume)!.Value,
                    (b.Volume-2*prev.Volume+bars[i-2].Volume)!.Value,volume>0?b.Volume/volume:null,
                    previous?.Max(x=>x.High),previous?.Min(x=>x.Low),
                    levels.Count(x=>x.Low<=s.Support*1.0005m),levels.Count(x=>x.High>=s.Resistance*.9995m),
                    b.Close<opening.Min(x=>x.Low),b.Close>opening.Max(x=>x.High),
                    states[i-1].Features?.Compression<2 && f.Expansion>=1.5m,
                    z,mad>0?(y-med)/(1.4826*mad):null,ew,pos,neg,r.Regime,r.Transitions,duration,r.Supporting,r.Advanced)
                {
                    Levels=new(opening.Max(v=>v.High),opening.Min(v=>v.Low),s.Resistance,s.Support,
                        prev.Close,b.Volume!.Value),
                    Block=new(block[^1].EndTimeUtc,block[0].Open,block.Max(v=>v.High),block.Min(v=>v.Low),
                        block[^1].Close,block.Sum(v=>v.Volume!.Value))
                };
            }
            if(pos>=5 || neg>=5) pos=neg=0;
        }
        return output;
    }
}
