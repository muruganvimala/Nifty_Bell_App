using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Controllers;
using NseMcpApi.Hubs;
using System.Net;

namespace NiftyPrediction.Tests;

public sealed class MarketSyncTests
{
    private readonly DateOnly day=new(2026,12,31);
    private static string Folder()=>Path.Combine(Path.GetTempPath(),"nifty-sync-test-"+Guid.NewGuid().ToString("N"));
    private sealed class Clock(DateTimeOffset now):TimeProvider{public override DateTimeOffset GetUtcNow()=>now;}
    private sealed class Repo:IMarketCandleRepository
    {
        public List<MarketCandle> Rows=[];
        public Task<IReadOnlyList<MarketCandle>> GetAsync(string s,CandleInterval i,DateTimeOffset f,DateTimeOffset t,CancellationToken ct)=>Task.FromResult<IReadOnlyList<MarketCandle>>(Rows.Where(c=>c.Symbol==s&&c.Interval==i&&c.StartUtc>=f&&c.StartUtc<=t).ToArray());
        public Task<MarketCandle?> GetLatestAsync(string s,CandleInterval i,CancellationToken ct)=>Task.FromResult<MarketCandle?>(null);
        public Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> candles,CancellationToken ct){Rows.AddRange(candles);return Task.FromResult(new CandleUpsertResult(candles.Count,0));}
    }
    private static MarketCandle Bar(DateTimeOffset t,decimal? volume=10,CandleDataQuality quality=CandleDataQuality.HistoricalValidated)=>new("BEL",CandleInterval.OneMinute,t,100,101,99,100,volume,true,quality);
    [Fact]
    public async Task PreviewSeparatesMissingInvalidAndValidLiveRowsWithoutChangingThem()
    {
        var repo=new Repo();var t=NseCalendar.Open(day);
        repo.Rows.Add(Bar(t,10,CandleDataQuality.Observed));repo.Rows.Add(Bar(t.AddMinutes(1),null,CandleDataQuality.Sparse));
        var folder=Folder();try{
            var p=await new MarketSyncPlanner(repo,new FileMarketSyncStore(folder),new Clock(t.AddMinutes(4)),new()).Preview(new("Today",Series:[new("BEL",1)]),default);
            var c=Assert.Single(p.Coverage);Assert.Equal(3,c.Expected);Assert.Equal(1,c.Present);Assert.Equal(1,c.Invalid);Assert.Equal(1,c.Missing);
            Assert.Null(repo.Rows[1].Volume);Assert.Equal(2,repo.Rows.Count);Assert.Equal(2,p.Actionable);
        }finally{Directory.Delete(folder,true);}
    }
    [Theory]
    [InlineData("Last7",6)] [InlineData("Last30",29)] [InlineData("Today",0)]
    public async Task DatePresetsUseIstAndCalendar(string range,int days)
    {
        var folder=Folder();try{
            var p=await new MarketSyncPlanner(new Repo(),new FileMarketSyncStore(folder),new Clock(NseCalendar.Close(day).AddHours(1)),new()).Preview(new(range,Series:[new("BEL",5)]),default);
            Assert.Equal(day.AddDays(-days),p.FromDate);Assert.Equal(day,p.ToDate);Assert.All(p.Coverage,c=>Assert.Equal(0,c.UnverifiedDates));
        }finally{Directory.Delete(folder,true);}
    }
    [Fact]
    public async Task InvalidScopeAndFutureDatesAreRejected()
    {
        var p=new MarketSyncPlanner(new Repo(),new FileMarketSyncStore(Folder()),new Clock(NseCalendar.Close(day)),new());
        await Assert.ThrowsAsync<ArgumentException>(()=>p.Preview(new("Today",Series:[new("NIFTY",1)]),default));
        await Assert.ThrowsAsync<ArgumentException>(()=>p.Preview(new("Custom",day,day.AddDays(1)),default));
    }
    [Fact]
    public async Task StoreSurvivesRestartAndWorkerRequiresAuthorizationAndSingleActiveJob()
    {
        var folder=Folder();try{
            var store=new FileMarketSyncStore(folder);var clock=new Clock(NseCalendar.Close(day).AddHours(1));
            var p=await new MarketSyncPlanner(new Repo(),store,clock,new()).Preview(new("Today",Series:[new("BEL",1)]),default);
            using var sp=new ServiceCollection().BuildServiceProvider();
            using var worker=new MarketSyncWorker(sp.GetRequiredService<IServiceScopeFactory>(),store,new(){DetectOnStartup=false},null!,clock);
            await Assert.ThrowsAsync<ArgumentException>(()=>worker.Start(p.Id,false,true,default));
            var job=await worker.Start(p.Id,true,true,default);
            Assert.Equal("Queued",job.State);
            Assert.Single(Directory.GetFiles(Path.Combine(folder,job.Id),"authorization-*.json"));
            await Assert.ThrowsAsync<InvalidOperationException>(()=>worker.Start(p.Id,true,true,default));
            await worker.Cancel(job.Id,default);
            var restarted=new FileMarketSyncStore(folder);Assert.Equal("Cancelled",Assert.Single(await restarted.History(default)).State);
            Assert.Equal(p.Id,(await restarted.Preview(p.Id,default))!.Id);
            // No worker execution, broker call or SQL write is needed to verify these gates.
        }finally{try{Directory.Delete(folder,true);}catch(IOException){/* lease disposed by process; this isolated test has no production paths */}}
    }
    [Fact]
    public async Task RemoteAndCrossSiteMutationsAreRejected()
    {
        var c=new MarketSyncController(null!,null!,null!){ControllerContext=new(){HttpContext=new DefaultHttpContext()}};
        c.HttpContext.Connection.RemoteIpAddress=IPAddress.Parse("192.0.2.1");
        Assert.Equal(403,Assert.IsType<ObjectResult>(await c.Preview(new(),default)).StatusCode);
        c.HttpContext.Connection.RemoteIpAddress=IPAddress.Loopback;c.Request.Headers.Origin="https://evil.example";
        Assert.Equal(403,Assert.IsType<ObjectResult>(await c.Start(new("test",true,true),default)).StatusCode);
    }
    private sealed class Source(bool partial=false):IHistoricalCandleSource
    {
        public int Calls;
        public Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument,CandleInterval interval,DateTimeOffset from,DateTimeOffset to,CancellationToken ct)
        {Calls++;return Task.FromResult<IReadOnlyList<MarketCandle>>(partial?[]:[Bar(from.ToUniversalTime())]);}
    }
    [Fact]
    public async Task CompleteResponseCacheSurvivesRestartButPartialResponsesAreNeverCached()
    {
        var folder=Folder();var t=NseCalendar.Open(day);var instrument=new ResolvedInstrument("BEL","NSE","test");
        try{
            var source=new Source();var first=new SyncResponseCache(source,folder);
            var a=await first.GetAsync(instrument,CandleInterval.OneMinute,t,t.AddMinutes(1),default);
            var b=await new SyncResponseCache(source,folder).GetAsync(instrument,CandleInterval.OneMinute,t,t.AddMinutes(1),default);
            Assert.Equal(1,source.Calls);Assert.Equal(a.Single().Volume,b.Single().Volume);Assert.Equal(a.Single().StartUtc,b.Single().StartUtc);
            var partial=new Source(true);var cache=new SyncResponseCache(partial,folder);
            await cache.GetAsync(instrument,CandleInterval.OneMinute,t.AddMinutes(1),t.AddMinutes(2),default);
            await cache.GetAsync(instrument,CandleInterval.OneMinute,t.AddMinutes(1),t.AddMinutes(2),default);Assert.Equal(2,partial.Calls);
            var file=Directory.GetFiles(folder,"*.json").Single();await File.AppendAllTextAsync(file,"tampered");
            await Assert.ThrowsAsync<InvalidDataException>(()=>first.GetAsync(instrument,CandleInterval.OneMinute,t,t.AddMinutes(1),default));
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    [Fact]
    public async Task CompletedCutoffExcludesFutureSlotsAndResumeUsesPersistedCheckpoint()
    {
        var folder=Folder();try{
            var repo=new Repo();var t=NseCalendar.Open(day);var source=new Source();var status=new StatusStore();
            var request=new BackfillRequest("BEL",CandleInterval.OneMinute,day,day,true,CompletedThroughUtc:t.AddMinutes(1));
            var runner=new HistoricalCandleBackfillService(new Resolver(),source,repo,status,new FileHistoricalCheckpointStore(folder),new Clock(t.AddMinutes(2)));
            var result=await runner.RunAsync(request,default);Assert.Equal("Completed",result.Status);Assert.Equal(1,result.InsertedCandles);
            runner=new(new Resolver(),source,repo,status,new FileHistoricalCheckpointStore(folder),new Clock(t.AddMinutes(3)));
            await runner.RunAsync(request,default);Assert.Equal(1,source.Calls);Assert.Single(repo.Rows);Assert.All(repo.Rows,c=>Assert.True(c.EndTimeUtc<=request.CompletedThroughUtc));
        }finally{Directory.Delete(folder,true);}
    }
    private sealed class Resolver:IInstrumentResolver{public Task<ResolvedInstrument> ResolveAsync(string symbol,CancellationToken ct)=>Task.FromResult(new ResolvedInstrument(symbol,"NSE","test"));}
    private sealed class StatusStore:IMarketCollectionStatusStore
    {BackfillStatusDto? value;public Task<BackfillStatusDto?> GetAsync(CancellationToken ct)=>Task.FromResult(value);public Task SetAsync(BackfillStatusDto v,CancellationToken ct){value=v;return Task.CompletedTask;}}

    [SqlSyncFact]
    public async Task SqlRepairIsTransactionalIdempotentPreservesValidLiveRowsAndArchivesOriginals()
    {
        var name="NiftySyncTest_"+Guid.NewGuid().ToString("N");var folder=Folder();var t=NseCalendar.Open(day);
        var cs=$"Server=(localdb)\\MSSQLLocalDB;Database={name};Trusted_Connection=True;TrustServerCertificate=True";
        await using var db=new MarketDataDbContext(new DbContextOptionsBuilder<MarketDataDbContext>().UseSqlServer(cs).Options);
        try{
            await db.Database.EnsureCreatedAsync();
            db.Candles.AddRange(Bar(t,20,CandleDataQuality.Observed),Bar(t.AddMinutes(1),null,CandleDataQuality.Sparse));await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var repair=new HistoricalRepairRepository(db,folder,new Clock(t.AddHours(8)));
            var result=await repair.UpsertAsync([Bar(t,999),Bar(t.AddMinutes(1),30),Bar(t.AddMinutes(2),40)],default);
            Assert.Equal(1,result.Inserted);Assert.Equal(1,result.SkippedDuplicates);Assert.Equal(1,repair.Repaired);
            var rows=await db.Candles.AsNoTracking().OrderBy(c=>c.StartUtc).ToArrayAsync();Assert.Equal(3,rows.Length);Assert.Equal(20,rows[0].Volume);Assert.Equal(CandleDataQuality.Observed,rows[0].DataQuality);
            Assert.Equal(30,rows[1].Volume);Assert.Equal(CandleDataQuality.HistoricalValidated,rows[1].DataQuality);
            using var audit=System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Directory.GetFiles(folder,"*.prepared.json").Single()));
            var repaired=audit.RootElement.GetProperty("Rows").EnumerateArray().Single(r=>r.GetProperty("Original").ValueKind!=System.Text.Json.JsonValueKind.Null);
            Assert.Equal((int)CandleDataQuality.Sparse,repaired.GetProperty("Original").GetProperty("DataQuality").GetInt32());
            Assert.Equal(System.Text.Json.JsonValueKind.Null,repaired.GetProperty("Original").GetProperty("Volume").ValueKind);
            Assert.Equal(t.AddHours(8),repaired.GetProperty("AvailableAtUtc").GetDateTimeOffset());
            await repair.UpsertAsync([Bar(t.AddMinutes(1),999)],default);Assert.Equal(30,(await db.Candles.AsNoTracking().SingleAsync(c=>c.StartUtc==t.AddMinutes(1))).Volume);
            var blocked=Path.Combine(folder,"not-a-directory");await File.WriteAllTextAsync(blocked,"block");
            var failing=new HistoricalRepairRepository(db,blocked,new Clock(t.AddHours(8)));
            await Assert.ThrowsAsync<IOException>(()=>failing.UpsertAsync([Bar(t.AddMinutes(3))],default));db.ChangeTracker.Clear();Assert.Equal(3,await db.Candles.CountAsync());
        }finally{if(!name.StartsWith("NiftySyncTest_"))throw new InvalidOperationException();await db.Database.EnsureDeletedAsync();if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    private sealed class SqlSyncFact:FactAttribute{public SqlSyncFact(){if(Environment.GetEnvironmentVariable("NIFTY_SYNC_SQL_TEST")!="1")Skip="Set NIFTY_SYNC_SQL_TEST=1 to run isolated LocalDB integration; production SQL is never used.";}}
}
