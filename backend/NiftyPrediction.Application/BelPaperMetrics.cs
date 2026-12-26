using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public record PaperSummary(int Minutes,int TotalSignals,int EvaluatedSignals,int EvaluatedTrades,
    int Wins,int Losses,double? WinRate,double? Precision,double? Recall,decimal? AverageReturn,
    decimal? MedianReturn,decimal? MaximumAdverseExcursion,double? FalseAlarmsPerSession,double? FalseAlarmRate);

public static class BelPaperMetrics
{
    static double? Ratio(int n,int d)=>d==0?null:n/(double)d;
    static string Period(BelPaperSignal s)=>s.TimestampIst.Hour switch { <12=>"Morning", <14=>"Midday", _=>"Afternoon" };
    static string Regime(BelPaperSignal s)
    {
        var values=new[]{s.Inputs.Nifty,s.Inputs.BankNifty,s.Inputs.NiftyPse};
        return values.Contains("Unavailable")?"Unavailable":values.Count(x=>x=="Bearish")>=2?"Bearish":
            values.Count(x=>x=="Bullish")>=2?"Bullish":"Mixed";
    }

    public static PaperSummary Summary(IEnumerable<BelPaperSignal> rows,int minutes)
    {
        var all=rows.ToArray();
        var observed=all.Select(s=>(Signal:s,Mark:minutes switch {
            3=>s.After3,5=>s.After5,10=>s.After10,_=>throw new ArgumentOutOfRangeException(nameof(minutes))
        })).Where(x=>x.Mark!=null).ToArray();
        var trades=observed.Where(x=>x.Signal.EntryUtc.HasValue).Select(x=>x.Mark!).ToArray();
        var values=trades.Select(x=>x.Return).Order().ToArray();
        int n=values.Length, wins=values.Count(x=>x>0), losses=n-wins;
        int positives=observed.Count(x=>x.Mark!.Return>0);
        var days=observed.Select(x=>NseCalendar.Date(x.Signal.TimestampUtc)).Distinct().Count();
        return new(minutes,all.Length,observed.Length,n,wins,losses,Ratio(wins,n),Ratio(wins,n),
            Ratio(wins,positives),n==0?null:values.Average(),n==0?null:(values[(n-1)/2]+values[n/2])/2,
            n==0?null:trades.Max(x=>x.Adverse),Ratio(losses,days),Ratio(losses,observed.Length-positives));
    }

    static PaperSummary[] Horizons(IEnumerable<BelPaperSignal> rows)=>
        new[]{3,5,10}.Select(m=>Summary(rows,m)).ToArray();

    public static object Performance(BelPaperSignal[] rows)=>new {
        overall=Summary(rows,10),byHorizon=Horizons(rows),
        byTimeOfDay=rows.GroupBy(Period).ToDictionary(g=>g.Key,g=>Horizons(g)),
        byMarketRegime=rows.GroupBy(Regime).ToDictionary(g=>g.Key,g=>Horizons(g))
    };

    public static object Coverage(BelPaperSignal[] rows)=>new {
        totalSignals=rows.Length,open=rows.Count(x=>x.Status=="OPEN"),
        completed=rows.Count(x=>x.Status is "WON" or "LOST"),expired=rows.Count(x=>x.Status=="EXPIRED"),
        noTrade=rows.Count(x=>x.Status=="NO_TRADE"),
        bothModels=rows.Count(x=>x.Inputs.TargetAProbability!=null && x.Inputs.TargetBProbability!=null),
        missingOutcomes=rows.Count(x=>x.FinishedUtc!=null && x.After10==null),
        byType=rows.GroupBy(x=>x.SignalType).ToDictionary(g=>g.Key,g=>g.Count()),
        sessions=rows.GroupBy(x=>NseCalendar.Date(x.TimestampUtc)).Select(g=>new {
            day=g.Key,signals=g.Count(),minutes=g.Select(x=>x.TimestampUtc).Distinct().Count(),
            first=g.Min(x=>x.TimestampUtc),last=g.Max(x=>x.TimestampUtc),
            gaps=(int)(g.Max(x=>x.TimestampUtc)-g.Min(x=>x.TimestampUtc)).TotalMinutes+1-
                g.Select(x=>x.TimestampUtc).Distinct().Count()
        })
    };
}
