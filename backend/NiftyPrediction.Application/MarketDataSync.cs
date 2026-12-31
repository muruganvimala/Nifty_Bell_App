using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed record SyncSelection(string Symbol,int Interval);
public sealed record MarketSyncRequest(string Range="Today",DateOnly? FromDate=null,DateOnly? ToDate=null,SyncSelection[]? Series=null);
public sealed record SyncCoverage(SyncSelection Series,int Expected,int Present,int Missing,int Invalid,int UnverifiedDates,int PlannedChunks);
public sealed record MarketSyncPreview(string Id,MarketSyncRequest Request,DateOnly FromDate,DateOnly ToDate,DateTimeOffset AsOfUtc,SyncCoverage[] Coverage)
{
    public int Actionable=>Coverage.Sum(x=>x.Missing+x.Invalid);
    public bool ResearchOnly=>true;
    public string Classification=>"HISTORICAL_RECOVERY";
}
public sealed record SyncSeriesResult(SyncSelection Series,string Status,int Inserted,int Repaired,int Duplicates,int FailedRequests);
public sealed record SyncResearchResult(int FeatureRows,int EligibleRows,int ScoredTargets,int UnavailableTargets,string Classification="RETROSPECTIVE");
public sealed record MarketSyncJob(string Id,MarketSyncPreview Preview,string State,DateTimeOffset CreatedUtc,DateTimeOffset UpdatedUtc,
    SyncSeriesResult[] Results,string? Diagnostic=null,SyncResearchResult? Research=null,int CurrentSeries=0,
    BackfillStatusDto? Progress=null,int CurrentRepaired=0,DateOnly[]? ChangedDates=null)
{
    public bool ResearchOnly=>true;
    public string Decision=>"NO_TRADE";
    public string Classification=>"HISTORICAL_RECOVERY";
    public bool Active=>State is "Queued" or "Preflight" or "Collecting" or "Recomputing" or "Cancelling";
    public int PlannedChunks=>Preview.Coverage.Where(c=>c.Missing+c.Invalid>0).Sum(c=>c.PlannedChunks);
    public int CompletedChunks=>Results.Where(r=>r.Status=="Completed").Sum(r=>Preview.Coverage.Single(c=>c.Series==r.Series).PlannedChunks)+
        (Progress!=null&&!Results.Any(r=>r.Status=="Completed"&&r.Series.Symbol==Progress.Symbol&&r.Series.Interval==(int)Progress.Interval)?Progress.CompletedChunks:0);
    public double PercentageComplete=>PlannedChunks==0?0:Math.Min(100,100.0*CompletedChunks/PlannedChunks);
    public long ElapsedMilliseconds=>Math.Max(0,(long)(UpdatedUtc-CreatedUtc).TotalMilliseconds);
}
public interface IMarketSyncStore
{
    string DirectoryPath {get;}
    Task SavePreview(MarketSyncPreview preview,CancellationToken ct);
    Task<MarketSyncPreview?> Preview(string id,CancellationToken ct);
    Task Save(MarketSyncJob job,CancellationToken ct);
    Task<MarketSyncJob[]> History(CancellationToken ct);
}
public sealed class MarketSyncOptions
{
    public bool DetectOnStartup {get;set;}=true;
    public bool StartupRecoveryAuthorized {get;set;}
    public bool RegisteredIpConfirmed {get;set;}
    public DateTimeOffset? StartupAuthorizationUntilUtc {get;set;}
    public DateOnly EarliestDate {get;set;}=new(2024,1,1);
}

public sealed class MarketSyncPlanner(IMarketCandleRepository repo,IMarketSyncStore store,TimeProvider clock,MarketSyncOptions options)
{
    public static readonly SyncSelection[] Supported=[new("BEL",1),new("BEL",5),new("NIFTY",5),new("BANKNIFTY",5),new("PSE",5)];
    public async Task<MarketSyncPreview> Preview(MarketSyncRequest request,CancellationToken ct)
    {
        var now=clock.GetUtcNow().AddSeconds(-3);var today=NseCalendar.Date(now);
        var series=request.Series??Supported;
        if(series.Length==0||series.Length>5||series.Distinct().Count()!=series.Length||series.Any(x=>!Supported.Contains(x)))throw new ArgumentException("Select supported unique symbol/interval pairs.");
        var to=request.Range=="Custom"?request.ToDate??throw new ArgumentException("End date required."):today;
        var from=request.Range switch{
            "Today"=>today,"Last7"=>today.AddDays(-6),"Last30"=>today.AddDays(-29),
            "Custom"=>request.FromDate??throw new ArgumentException("Start date required."),
            "SinceSuccess"=>await SinceSuccess(series,ct),_=>throw new ArgumentException("Unknown date-range preset.")};
        if(from<options.EarliestDate||to>today||from>to||to.DayNumber-from.DayNumber>1200)throw new ArgumentException("Select verified dates within the supported history and no future dates.");
        List<SyncCoverage> coverage=[];
        foreach(var pair in series)
        {
            var interval=(CandleInterval)pair.Interval;
            var plan=HistoricalCollectionPlanner.Create(new(from,to,[pair.Symbol],[interval],true));
            int expected=0,present=0,missing=0,invalid=0;
            foreach(var chunk in plan.Chunks.Where(x=>x.UnverifiedDates.Count==0))
            {
                var starts=HistoricalCandleBackfillService.ExpectedStarts(pair.Symbol,interval,chunk.FromDate,chunk.ToDate).Where(t=>t.AddMinutes(pair.Interval)<=now).ToArray();
                if(starts.Length==0)continue;
                var existing=await repo.GetAsync(pair.Symbol,interval,starts[0],starts[^1],ct);
                var valid=HistoricalCandleQualityValidator.ExistingValidStarts(pair.Symbol,interval,chunk.FromDate,chunk.ToDate,existing,now);
                var stored=existing.Select(x=>x.StartUtc).ToHashSet();
                expected+=starts.Length;present+=starts.Count(valid.Contains);missing+=starts.Count(t=>!stored.Contains(t));invalid+=starts.Count(t=>stored.Contains(t)&&!valid.Contains(t));
            }
            coverage.Add(new(pair,expected,present,missing,invalid,plan.UnverifiedDateCount,plan.Chunks.Count));
        }
        var preview=new MarketSyncPreview(Guid.NewGuid().ToString("N"),request with{Series=series},from,to,now,coverage.ToArray());
        await store.SavePreview(preview,ct);return preview;
    }
    private async Task<DateOnly> SinceSuccess(SyncSelection[] series,CancellationToken ct)
    {
        var history=await store.History(ct);
        return series.Select(s=>history.Where(j=>j.State=="Completed"&&j.Results.Any(r=>r.Series==s&&r.Status=="Completed"))
            .Select(j=>j.Preview.ToDate).DefaultIfEmpty(options.EarliestDate).Max()).Min();
    }
}
