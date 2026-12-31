using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

// Used only by the explicitly authorized sync execution scope. Normal repository semantics are unchanged.
public sealed class HistoricalRepairRepository(MarketDataDbContext db,string journalDirectory,TimeProvider clock):IMarketCandleRepository
{
    private readonly EfMarketCandleRepository read=new(db);
    public int Repaired {get;private set;}
    public HashSet<DateOnly> ChangedDates {get;}=[];
    public Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol,CandleInterval interval,DateTimeOffset from,DateTimeOffset to,CancellationToken ct)=>read.GetAsync(symbol,interval,from,to,ct);
    public Task<MarketCandle?> GetLatestAsync(string symbol,CandleInterval interval,CancellationToken ct)=>read.GetLatestAsync(symbol,interval,ct);
    public async Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> candles,CancellationToken ct)
    {
        if(candles.Count==0)return new(0,0);
        var now=clock.GetUtcNow();
        foreach(var group in candles.GroupBy(c=>(c.Symbol,c.Interval)))
        {
            var validation=HistoricalCandleQualityValidator.Validate(group.Key.Symbol,group.Key.Interval,NseCalendar.Date(group.Min(c=>c.StartUtc)),NseCalendar.Date(group.Max(c=>c.StartUtc)),group,now);
            if(validation.Accepted.Count!=group.Count())throw new InvalidDataException("Repair requires unique validated finalized provider candles.");
        }
        int inserted=0,skipped=0,repaired=0;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        List<object> audit=[];
        HashSet<DateOnly> changed=[];
        foreach(var group in candles.GroupBy(c=>(c.Symbol,c.Interval)))
        {
            var from=group.Min(c=>c.StartUtc);var to=group.Max(c=>c.StartUtc);
            var existing=await db.Candles.Where(c=>c.Symbol==group.Key.Symbol&&c.Interval==group.Key.Interval&&c.StartUtc>=from&&c.StartUtc<=to).ToArrayAsync(ct);
            var valid=HistoricalCandleQualityValidator.ExistingValidStarts(group.Key.Symbol,group.Key.Interval,NseCalendar.Date(from),NseCalendar.Date(to),existing,now);
            var map=existing.ToDictionary(c=>c.StartUtc);
            foreach(var next in group)
            {
                if(valid.Contains(next.StartUtc)){skipped++;continue;}
                map.TryGetValue(next.StartUtc,out var original);
                // Serialize before EF changes private entity properties.
                audit.Add(new{Original=original==null?(JsonElement?)null:JsonSerializer.SerializeToElement(original),Replacement=next,AvailableAtUtc=now,Classification="HISTORICAL_RECOVERY"});
                changed.Add(NseCalendar.Date(next.StartUtc));
                if(original==null){db.Candles.Add(next);inserted++;}
                else{db.Entry(original).CurrentValues.SetValues(new{next.Open,next.High,next.Low,next.Close,next.Volume,next.IsFinal,next.DataQuality,next.ObservedTickCount});repaired++;}
            }
        }
        Directory.CreateDirectory(journalDirectory);
        var journal=Path.Combine(journalDirectory,Guid.NewGuid().ToString("N"));
        await using(var stream=new FileStream(journal+".prepared.json",FileMode.CreateNew,FileAccess.Write,FileShare.None,16384,FileOptions.WriteThrough))
        {await JsonSerializer.SerializeAsync(stream,new{PreparedUtc=now,Provider="AngelOneSmartAPI",RawResponses="Existing historical raw-response archive",Rows=audit},cancellationToken:ct);await stream.FlushAsync(ct);stream.Flush(true);}
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        ChangedDates.UnionWith(changed);
        Repaired+=repaired;
        await File.WriteAllTextAsync(journal+".committed.json",JsonSerializer.Serialize(new{CommittedUtc=clock.GetUtcNow(),Inserted=inserted,Repaired=repaired,Skipped=skipped}),CancellationToken.None);
        db.ChangeTracker.Clear();return new(inserted,skipped);
    }
}
