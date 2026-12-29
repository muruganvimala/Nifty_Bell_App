using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public record ResearchOutcome(string Target,int Minutes,int Evaluated,int CorrectWarnings,int FalseWarnings,
    int MissedWindows,int DistinctMovements,int MissedMovements,double? AverageLeadMinutes,int CorrectClass);
public record ObservationCoverage(string Symbol,int Minutes,int Expected,int Valid,DateTimeOffset? LatestCloseUtc,
    DateTimeOffset[] MissingStartsUtc);

public static class ObservationReport
{
    public static bool Eligible(MarketCandle c)=>c.IsFinal && c.Low>0 &&
        (c.Symbol!="BEL" || c.Volume is >=0) &&
        (c.DataQuality is CandleDataQuality.HistoricalValidated or CandleDataQuality.Complete ||
         c.Interval==CandleInterval.OneMinute && c.DataQuality==CandleDataQuality.Observed);

    public static ObservationCoverage[] Coverage(DateOnly day,DateTimeOffset now,IEnumerable<MarketCandle> rows)
    {
        var open=NseCalendar.Open(day);
        List<ObservationCoverage> output=[];
        foreach(var symbol in new[]{"BEL","NIFTY","BANKNIFTY","PSE","DEFENCE"})
        foreach(int minutes in new[]{1,5})
        {
            if(minutes==1 && symbol is not ("BEL" or "NIFTY")) continue;
            var expected=NseCalendar.Known(day)?HistoricalCandleBackfillService.ExpectedStarts(symbol,(CandleInterval)minutes,day,day)
                .Where(t=>t.AddMinutes(minutes)<=now).ToArray():[];
            var map=rows.Where(c=>c.Symbol==symbol && (int)c.Interval==minutes).ToLookup(c=>c.StartUtc);
            var valid=expected.Where(t=>map[t].Count()==1 && Eligible(map[t].Single())).ToArray();
            output.Add(new(symbol,minutes,expected.Length,valid.Length,valid.Length>0?valid[^1].AddMinutes(minutes):null,
                expected.Except(valid).ToArray()));
        }
        return output.ToArray();
    }

    // Labels are computed after the session. Neither labels nor report observations go back into inference.
    public static ResearchOutcome[] Evaluate(DateOnly day,DateTimeOffset now,MarketCandle[] rows,
        BelPaperSignal[] signals,PredictionHistory[] predictions)
    {
        var open=NseCalendar.Open(day);
        var close=NseCalendar.Close(day);
        var results=new List<ResearchOutcome>();
        foreach(var (target,horizon,step) in new[]{("A",3,1),("B",5,1),("RULE_10M_0.3PCT",10,1),
            ("BEL_RISK",15,5),("BEL_DIRECTION",15,5)})
        {
            var candles=rows.Where(c=>c.Symbol=="BEL" && (int)c.Interval==step).ToLookup(c=>c.StartUtc);
            List<(DateTimeOffset Time,bool Hit,bool Alert,DateTimeOffset Event,double Lead,bool Correct)> scores=[];
            void Score(DateTimeOffset t,DateTimeOffset recorded,bool alert,decimal? atr,string? direction)
            {
                if(t<=open || recorded<t || recorded>=t.AddMinutes(1) || t.AddMinutes(horizon)>close ||
                    t.AddMinutes(horizon)>now || target=="B" && !(atr>0)) return;
                var series=Enumerable.Range(-1,horizon/step+1).Select(k=>candles[t.AddMinutes(step*k)]).ToArray();
                if(series.Any(x=>x.Count()!=1 || !Eligible(x.Single()))) return;
                decimal start=series[0].Single().Close;
                var future=series.Skip(1).Select(x=>x.Single()).ToArray();
                decimal ret=future[^1].Close/start-1;
                var label=ret<-.0005m?"DOWN":ret>.0005m?"UP":"SIDEWAYS";
                var hit=target switch
                {
                    "A" or "RULE_10M_0.3PCT"=>ret<-.003m?future[^1]:null,
                    "B"=>future.FirstOrDefault(x=>x.Low<=start-2*atr),
                    "BEL_DIRECTION"=>label=="DOWN"?future[^1]:null,
                    _=>future.FirstOrDefault(x=>x.Low<=start*.997m)
                };
                var end=hit?.EndTimeUtc??t;
                scores.Add((t,hit!=null,alert,end,(end-recorded).TotalMinutes,
                    direction==null?alert==(hit!=null):direction==label));
            }
            if(step==1)
            {
                foreach(var s in signals.Where(s=>s.Inputs.DataQuality=="Valid").OrderBy(s=>s.RecordedUtc).DistinctBy(s=>s.TimestampUtc))
                {
                    if(target=="A" && s.Inputs.TargetAProbability==null || target=="B" && s.Inputs.TargetBProbability==null) continue;
                    var alert=target switch {"A"=>s.Inputs.DecisionA=="SUDDEN_FALL_RISK","B"=>s.Inputs.DecisionB=="SUDDEN_FALL_RISK",
                        _=>s.SignalType is "EARLY_FALL_WARNING" or "STRONG_FALL_WARNING" or "SUDDEN_FALL_RISK"};
                    Score(s.TimestampUtc,s.RecordedUtc,alert,s.Inputs.Atr,null);
                }
            }
            else foreach(var p in predictions.Where(p=>p.Symbol=="BEL" && p.ModelVersion.StartsWith(target.Replace('_','-')+"-") &&
                p.DataQuality is "ValidatedWithLive" or "HistoricalValidated").OrderBy(p=>p.PredictionTimeUtc).DistinctBy(p=>p.InputCandleTimeUtc))
                Score(p.InputCandleTimeUtc.AddMinutes(5),p.PredictionTimeUtc,p.PredictionClass is "FALL" or "DOWN",null,
                    target=="BEL_DIRECTION"?p.PredictionClass:null);
            var events=scores.Where(x=>x.Hit).GroupBy(x=>x.Event).ToArray();
            results.Add(new(target,horizon,scores.Count,scores.Count(x=>x.Hit && x.Alert),scores.Count(x=>!x.Hit && x.Alert),
                scores.Count(x=>x.Hit && !x.Alert),events.Length,events.Count(g=>g.All(x=>!x.Alert)),
                events.Where(g=>g.Any(x=>x.Alert)).Select(g=>(double?)g.Where(x=>x.Alert).Max(x=>x.Lead)).Average(),
                scores.Count(x=>x.Correct)));
        }
        return results.ToArray();
    }
}
