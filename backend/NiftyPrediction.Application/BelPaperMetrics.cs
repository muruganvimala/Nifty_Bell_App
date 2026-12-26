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

    // Keep numeric returns for exact medians, never the entire journal or its JSON payloads.
    private sealed class Horizon(int minutes)
    {
        private readonly HashSet<DateOnly> _days = [];
        private readonly List<decimal> _returns = [];
        private int _total, _observed, _positive, _wins;
        private decimal? _adverse;

        public void Add(BelPaperSignal row)
        {
            _total++;
            var mark = minutes switch {
                3 => row.After3, 5 => row.After5, 10 => row.After10,
                _ => throw new ArgumentOutOfRangeException(nameof(minutes))
            };
            if (mark == null) return;
            _observed++;
            _days.Add(NseCalendar.Date(row.TimestampUtc));
            if (mark.Return > 0) _positive++;
            if (row.EntryUtc == null) return;
            if (mark.Return > 0) _wins++;
            _returns.Add(mark.Return);
            _adverse = Math.Max(_adverse ?? mark.Adverse,mark.Adverse);
        }

        public PaperSummary Result()
        {
            _returns.Sort();
            int count = _returns.Count, losses = count - _wins;
            return new(minutes,_total,_observed,count,_wins,losses,Ratio(_wins,count),Ratio(_wins,count),
                Ratio(_wins,_positive),count==0 ? null : _returns.Average(),
                count==0 ? null : (_returns[(count-1)/2]+_returns[count/2])/2,
                _adverse,Ratio(losses,_days.Count),Ratio(losses,_observed-_positive));
        }
    }

    public static PaperSummary Summary(IEnumerable<BelPaperSignal> rows,int minutes)
    {
        var horizon = new Horizon(minutes);
        foreach (var row in rows) horizon.Add(row);
        return horizon.Result();
    }

    private sealed class PerformanceReport
    {
        private static Horizon[] Create() => [new(3),new(5),new(10)];
        private readonly Horizon[] _all = Create();
        private readonly Dictionary<string,Horizon[]> _periods = new(), _regimes = new();

        public void Add(BelPaperSignal row)
        {
            void Group(Dictionary<string,Horizon[]> groups,string key)
            {
                if (!groups.TryGetValue(key,out var values)) groups[key] = values = Create();
                foreach (var value in values) value.Add(row);
            }
            foreach (var value in _all) value.Add(row);
            Group(_periods,Period(row));
            Group(_regimes,Regime(row));
        }

        public object Result()
        {
            static PaperSummary[] Summarize(Horizon[] group) => group.Select(x=>x.Result()).ToArray();
            var byHorizon = Summarize(_all);
            return new { overall=byHorizon[2],byHorizon,
                byTimeOfDay=_periods.ToDictionary(g=>g.Key,g=>Summarize(g.Value)),
                byMarketRegime=_regimes.ToDictionary(g=>g.Key,g=>Summarize(g.Value)) };
        }
    }

    private sealed class CoverageReport
    {
        private sealed class Session
        {
            public int Count;
            public readonly HashSet<DateTimeOffset> Minutes = [];
        }
        private int _total, _open, _completed, _expired, _abstained, _both, _missing;
        private readonly Dictionary<string,int> _types = new();
        private readonly Dictionary<DateOnly,Session> _sessions = new();

        public void Add(BelPaperSignal row)
        {
            _total++;
            switch (row.Status)
            {
                case "OPEN": _open++; break;
                case "WON": case "LOST": _completed++; break;
                case "EXPIRED": _expired++; break;
                case "NO_TRADE": _abstained++; break;
            }
            if (row.Inputs.TargetAProbability!=null && row.Inputs.TargetBProbability!=null) _both++;
            if (row.FinishedUtc!=null && row.After10==null) _missing++;
            _types[row.SignalType] = _types.GetValueOrDefault(row.SignalType)+1;
            var day = NseCalendar.Date(row.TimestampUtc);
            if (!_sessions.TryGetValue(day,out var session)) _sessions[day] = session = new();
            session.Count++;
            session.Minutes.Add(row.TimestampUtc);
        }

        public object Result() => new {
            totalSignals=_total,open=_open,completed=_completed,expired=_expired,noTrade=_abstained,
            bothModels=_both,missingOutcomes=_missing,byType=_types,
            sessions=_sessions.Select(pair=>{
                var times=pair.Value.Minutes;
                var first=times.Min();
                var last=times.Max();
                return new {day=pair.Key,signals=pair.Value.Count,minutes=times.Count,first,last,
                    gaps=(int)(last-first).TotalMinutes+1-times.Count};
            }).ToArray()
        };
    }

    public static async Task<object> PerformanceAsync(IAsyncEnumerable<BelPaperSignal> rows,CancellationToken ct)
    {
        var report = new PerformanceReport();
        await foreach (var row in rows.WithCancellation(ct)) report.Add(row);
        return report.Result();
    }

    public static async Task<object> CoverageAsync(IAsyncEnumerable<BelPaperSignal> rows,CancellationToken ct)
    {
        var report = new CoverageReport();
        await foreach (var row in rows.WithCancellation(ct)) report.Add(row);
        return report.Result();
    }

    public static object Performance(BelPaperSignal[] rows)
    {
        var report = new PerformanceReport();
        foreach (var row in rows) report.Add(row);
        return report.Result();
    }

    public static object Coverage(BelPaperSignal[] rows)
    {
        var report = new CoverageReport();
        foreach (var row in rows) report.Add(row);
        return report.Result();
    }
}
