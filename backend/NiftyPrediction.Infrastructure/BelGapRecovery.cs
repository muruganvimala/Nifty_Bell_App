using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

// Deliberately separate from dataset creation. One explicitly selected, completed session.
public sealed class BelGapRecovery(IMarketCandleRepository repo,NseCalendar calendar,TimeProvider clock,
    BelUniverse universe,IHistoricalCandleSource source)
{
    public async Task<object> Run(DateOnly day,bool apply,CancellationToken ct)
    {
        if(day.Year<2000 || !calendar.IsTradingDay(day) || day>=NseCalendar.Date(clock.GetUtcNow()))
            throw new ArgumentException("Expected a completed configured trading day");
        var open=NseCalendar.Open(day);
        var rows=await repo.GetAsync("BEL",CandleInterval.OneMinute,open,NseCalendar.Close(day).AddMinutes(-1),ct);
        var expected=NseCalendar.Windows(day).SelectMany(w=>Enumerable.Range(0,(int)(w.End-w.Start).TotalMinutes)
            .Select(i=>w.Start.AddMinutes(i))).ToHashSet();
        var missing=expected.Except(rows.Select(x=>x.StartUtc)).ToHashSet();
        var invalid=rows.Where(c=>expected.Contains(c.StartUtc) && !ObservationReport.Eligible(c))
            .Select(c=>c.StartUtc).Distinct().Order().ToArray();
        if(!apply || missing.Count==0) return new {day,Apply=false,Missing=missing.Order().ToArray(),InvalidExisting=invalid};
        var instrument=(await universe.ResolveAsync(ct)).Single(x=>x.Symbol=="BEL" && x.Exchange=="NSE");
        var start=open.ToOffset(TimeSpan.FromMinutes(330));
        var result=await source.GetAsync(instrument,CandleInterval.OneMinute,start,NseCalendar.Close(day).ToOffset(start.Offset),ct);
        var eligible=result.Where(x=>x.Symbol=="BEL" && x.Interval==CandleInterval.OneMinute &&
            x.StartUtc.Offset==TimeSpan.Zero && missing.Contains(x.StartUtc) && x.DataQuality==CandleDataQuality.HistoricalValidated &&
            ObservationReport.Eligible(x) && x.Volume%1==0 && x.Low<=Math.Min(x.Open,x.Close) && x.High>=Math.Max(x.Open,x.Close))
            .GroupBy(x=>x.StartUtc).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
        var saved=await repo.UpsertAsync(eligible,ct);
        return new {day,Apply=true,Requested=missing.Count,Returned=eligible.Length,saved.Inserted,saved.SkippedDuplicates};
    }
}
