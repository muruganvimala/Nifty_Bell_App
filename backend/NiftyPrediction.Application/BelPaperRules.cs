using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public interface IBelPaperPublisher
{
    Task PublishPaperAsync(BelPaperSignal signal, bool created, CancellationToken ct);
}

public static class BelPaperRules
{
    public const string Version = "BEL-EARLY-1M-V1";
    public static BelPaperSignal? Capture(BelEarlyWarning w, BelMinuteResult? a, BelMinuteResult? b,
        int? buying, DateTimeOffset now, NseCalendar calendar)
    {
        var t=w.CompletedUtc;
        var day=NseCalendar.Date(t);
        var open=NseCalendar.Open(day);
        if (w.Symbol!="BEL" || !calendar.IsTradingDay(day) || t.Offset!=TimeSpan.Zero ||
            t<=open || t>open.AddMinutes(375) || t>now || w.TimestampUtc!=t.AddMinutes(-1) ||
            (t-open).Ticks%TimeSpan.TicksPerMinute!=0) return null;

        bool Valid(BelMinuteResult? result,string target) =>
            result is { ModelVersion:Version, Experimental:true, Symbol:"BEL", DataQuality:"Valid",
                SuddenFallProbability:>=0 and <=1, ModelHash.Length:64 } &&
            result.ModelHash.All(char.IsAsciiHexDigit) && result.Target==target && result.TrainedThrough<day &&
            result.LatestCandleTimestampUtc==w.TimestampUtc && result.RuleScore==w.FallScore;
        if (!Valid(a,"A")) a=null;
        if (!Valid(b,"B")) b=null;
        string Index(string key)=>w.IndexDirections.GetValueOrDefault(key,"Unavailable");
        var inputs=new PaperInputs(w.Price,w.FallLevel,w.CombinedSignal,w.FallScore,w.RiseScore,buying,
            w.FiveMinuteSellingPressure,w.Vwap,w.Ema9,w.Ema20,w.Rsi,w.Atr,w.RelativeVolume,
            Index("NIFTY"),Index("BANKNIFTY"),Index("PSE"),w.DataQuality,
            a?.SuddenFallProbability,b?.SuddenFallProbability,a?.ModelHash,b?.ModelHash,
            a?.Prediction,b?.Prediction,w.FiveMinuteFallProbability);
        var type=w.CombinedSignal=="SUDDEN_FALL_RISK" ? w.CombinedSignal :
            w.FallLevel is "EARLY_FALL_WARNING" or "STRONG_FALL_WARNING" ? w.FallLevel :
            w.CombinedSignal=="UNAVAILABLE" ? "UNAVAILABLE" : "NO_TRADE";
        var valid=w.DataQuality=="Valid" && w.Price>0 && w.Atr>0 && w.Vwap>0 && w.Ema9>0 && w.Ema20>0 &&
            w.Rsi is >=0 and <=100 && w.RelativeVolume>=0 && buying is >=0 and <=9 &&
            w.FiveMinuteSellingPressure is >=0 and <=9 && w.FiveMinuteFallProbability is >=0 and <=1 &&
            new[]{inputs.Nifty,inputs.BankNifty,inputs.NiftyPse}.All(x=>x is "Bullish" or "Bearish" or "Flat");
        bool Agrees(BelMinuteResult? r)=>r is {Prediction:"SUDDEN_FALL_RISK",SelectedThreshold:double threshold}
            && threshold is .5 or .6 or .7 or .8 or .9 && r.SuddenFallProbability>=threshold;
        string? reason=!valid || a==null || b==null ? "Incomplete context or model unavailable" :
            type!="SUDDEN_FALL_RISK" || !Agrees(a) || !Agrees(b) ? "No consensus" :
            now>=t.AddMinutes(1) ? "Late decision" :
            t.AddMinutes(10)>open.AddMinutes(375) ? "Insufficient session remaining" : null;
        return new BelPaperSignal { TimestampUtc=t, RecordedUtc=now, Inputs=inputs, SignalType=type,
            EntryUtc=reason==null?t:null, EntryPrice=reason==null?w.Price:null,
            Status=reason==null?"OPEN":"NO_TRADE", Reason=reason };
    }

    // At close T, [T,T+1) is the first unseen candle. Never jump a gap or span overnight.
    public static bool Evaluate(BelPaperSignal s,IEnumerable<MarketCandle> rows,DateTimeOffset now)
    {
        if(s.FinishedUtc!=null || now<=s.TimestampUtc) return false;
        var close=NseCalendar.Open(NseCalendar.Date(s.TimestampUtc)).AddMinutes(375);
        var bars=rows.Where(c=>c.Symbol=="BEL" && c.Interval==CandleInterval.OneMinute &&
            c.StartUtc>=s.TimestampUtc && c.EndTimeUtc<=now && c.EndTimeUtc<=close).ToLookup(c=>c.StartUtc);
        var start=s.Inputs.Price;
        bool Finish(string reason)
        {
            if(s.Status=="OPEN") { s.Status="EXPIRED"; s.Reason=reason; }
            s.FinishedUtc=now;
            s.Revision++;
            return true;
        }
        if(start<=0) return Finish("Invalid entry reference");
        decimal adverse=0, favorable=0;
        var changed=false;
        for(int i=1;i<=10;i++)
        {
            var end=s.TimestampUtc.AddMinutes(i);
            if(end>close) return Finish("Session ended");
            if(end>now) break;
            var group=bars[end.AddMinutes(-1)];
            if(!group.Any() && now<end.AddSeconds(90)) break;
            if(group.Count()!=1) return Finish("Missing or duplicate minute");
            var c=group.Single();
            if(!c.IsFinal || c.StartUtc.Offset!=TimeSpan.Zero || c.Volume is null or <0 || c.Volume%1!=0 ||
                c.Low<=0 || c.Low>Math.Min(c.Open,c.Close) || c.High<Math.Max(c.Open,c.Close) ||
                c.DataQuality is not (CandleDataQuality.Complete or CandleDataQuality.Observed or CandleDataQuality.HistoricalValidated))
                return Finish("Invalid evaluation candle");
            adverse=Math.Max(adverse,decimal.Round(c.High/start-1,12));
            favorable=Math.Max(favorable,decimal.Round(1-c.Low/start,12));
            if(i is 3 or 5 or 10)
            {
                var mark=new PaperMark(i,end,now,c.Close,1-c.Close/start,adverse,favorable);
                if(i==3 && s.After3==null) { s.After3=mark; changed=true; }
                if(i==5 && s.After5==null) { s.After5=mark; changed=true; }
                if(i==10)
                {
                    s.After10=mark;
                    if(s.Status=="OPEN")
                    {
                        s.Status=mark.Return>0?"WON":"LOST";
                        s.Reason=mark.Return>0?"Lower ten-minute close":"Flat or higher ten-minute close";
                    }
                    s.FinishedUtc=now;
                    changed=true;
                }
            }
            if(s.MaxAdverse<adverse || s.MaxFavorable<favorable)
            {
                s.MaxAdverse=adverse;
                s.MaxFavorable=favorable;
                changed=true;
            }
        }
        if(changed) s.Revision++;
        return changed;
    }
}
