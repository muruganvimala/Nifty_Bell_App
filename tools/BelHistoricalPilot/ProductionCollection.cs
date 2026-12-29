using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

internal static class ProductionCollection
{
    public static async Task<int> RunAsync(bool execute, IConfiguration config, IOptions<SmartApiOptions> options, HttpClient http, string archiveRoot)
    {
        var first = new DateOnly(2024,1,1);
        var last = new DateOnly(2026,12,28);
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        var ct = cancellation.Token;
        var connection = config.GetConnectionString("MarketData") ?? throw new InvalidOperationException("SQL configuration missing.");
        var sql = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection);
        if (!string.Equals(sql.DataSource, @"DESKTOP-8IQS2SO\SQLEXPRESS123", StringComparison.OrdinalIgnoreCase) || sql.InitialCatalog != "NiftyMarketData")
            throw new InvalidOperationException("Unexpected configured SQL target.");
        var dbOptions = new DbContextOptionsBuilder<MarketDataDbContext>().UseSqlServer(connection).Options;
        await using var db = new MarketDataDbContext(dbOptions);
        await db.Database.OpenConnectionAsync(ct);
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            command.CommandText = "SELECT CAST(SERVERPROPERTY('ServerName') AS nvarchar(128)), DB_NAME()";
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct) || !string.Equals(reader.GetString(0),sql.DataSource,StringComparison.OrdinalIgnoreCase) || reader.GetString(1)!=sql.InitialCatalog)
                throw new InvalidOperationException("Unexpected actual SQL target.");
        }
        if ((await db.Database.GetPendingMigrationsAsync(ct)).Any()) throw new InvalidOperationException("Pending migrations.");
        Console.WriteLine($"SQL target verified, rows={await db.Candles.CountAsync(ct)}");
        var repo = new EfMarketCandleRepository(db);
        var rowCap = config.GetValue("MarketData:HistoricalMaximumExpectedRows", HistoricalCollectionPlanner.DefaultMaximumExpectedRows);
        var plan = HistoricalCollectionPlanner.Create(new HistoricalCollectionPlanRequest(first,last,MissingOnly:true,MaximumExpectedRows:rowCap,DeferObservedIndexTail:true));
        if (plan.UnverifiedDateCount != 0) throw new InvalidOperationException("Unverified schedule.");
        var pilot = new List<MarketCandle>();
        var identities = new Dictionary<string,string> { ["BEL"]="383", ["NIFTY"]="99926000", ["BANKNIFTY"]="99926009", ["PSE"]="99926024" };
        foreach (var file in Directory.EnumerateFiles(Path.Combine(archiveRoot,"phase3-pilot"),"*.json",SearchOption.AllDirectories))
        {
            var raw = JsonSerializer.Deserialize<HistoricalRawResponse>(await File.ReadAllTextAsync(file,ct),new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            var day = NseCalendar.Date(raw.RequestedFrom);
            if (day != new DateOnly(2024,2,8) && day != new DateOnly(2025,3,10)) throw new InvalidDataException("Unexpected pilot range.");
            if (raw.Provider!="AngelOneSmartAPI" || raw.Exchange!="NSE" || identities[raw.Symbol]!=raw.InstrumentToken || NseCalendar.Date(raw.RequestedTo)!=day.AddDays(1) || raw.Symbol!="BEL" && raw.Interval!=CandleInterval.FiveMinutes)
                throw new InvalidDataException("Pilot provenance mismatch.");
            using var json = JsonDocument.Parse(raw.RawJson);
            var parsed=SmartApiHistoricalCandleClient.ParseCandles(json.RootElement,raw.Symbol,raw.Interval,raw.RequestedFrom,raw.RequestedTo,raw.ReceivedAtUtc);
            var validated=HistoricalCandleQualityValidator.Validate(raw.Symbol,raw.Interval,day,day.AddDays(1),parsed.Candles);
            if (validated.Accepted.Count!=HistoricalCandleBackfillService.ExpectedStarts(raw.Symbol,raw.Interval,day,day.AddDays(1)).Count) throw new InvalidDataException("Pilot coverage mismatch.");
            pilot.AddRange(validated.Accepted);
        }
        if (pilot.Count!=2700 || pilot.DistinctBy(x=>(x.Symbol,x.Interval,x.StartUtc)).Count()!=2700) throw new InvalidDataException("Pilot inventory mismatch.");
        var connectivityDirectory = Path.Combine(archiveRoot,"phase3a-connectivity");
        if (Directory.Exists(connectivityDirectory))
        {
            var day=new DateOnly(2025,10,23);
            foreach (var file in Directory.EnumerateFiles(connectivityDirectory,"*.json",SearchOption.AllDirectories))
            {
                var raw=JsonSerializer.Deserialize<HistoricalRawResponse>(await File.ReadAllTextAsync(file,ct),new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                if(raw.Provider!="AngelOneSmartAPI" || raw.Symbol!="NIFTY" || raw.Exchange!="NSE" || raw.InstrumentToken!=identities["NIFTY"] || raw.Interval!=CandleInterval.FiveMinutes || NseCalendar.Date(raw.RequestedFrom)!=day || NseCalendar.Date(raw.RequestedTo)!=day) throw new InvalidDataException("Unexpected connectivity archive provenance.");
                using var json=JsonDocument.Parse(raw.RawJson);
                var parsed=SmartApiHistoricalCandleClient.ParseCandles(json.RootElement,raw.Symbol,raw.Interval,raw.RequestedFrom,raw.RequestedTo,raw.ReceivedAtUtc);
                pilot.AddRange(HistoricalCandleQualityValidator.Validate(raw.Symbol,raw.Interval,day,day,parsed.Candles).Accepted);
            }
            pilot=pilot.DistinctBy(x=>(x.Symbol,x.Interval,x.StartUtc)).ToList();
        }
        foreach(var group in plan.Chunks.GroupBy(x=>(x.Symbol,x.Interval)))
        {
            int expectedCount=0, existingCount=0, missingCount=0, requests=0, deferredCount=0;
            foreach(var chunk in group)
            {
                var expected=HistoricalCandleBackfillService.ExpectedStarts(chunk.Symbol,chunk.Interval,chunk.FromDate,chunk.ToDate);
                if(expected.Count==0) continue;
                var existing=await repo.GetAsync(chunk.Symbol,chunk.Interval,expected[0],expected[^1],ct);
                var present=HistoricalCandleQualityValidator.Validate(chunk.Symbol,chunk.Interval,chunk.FromDate,chunk.ToDate,existing).Accepted.Select(x=>x.StartUtc).ToHashSet();
                existingCount+=expected.Count(present.Contains);
                present.UnionWith(pilot.Where(x=>x.Symbol==chunk.Symbol && x.Interval==chunk.Interval).Select(x=>x.StartUtc));
                expectedCount+=expected.Count; missingCount+=expected.Count(t=>!present.Contains(t));
                var deferred=HistoricalCandleBackfillService.DeferredIndexTail(chunk.Symbol,expected,present);
                deferredCount+=deferred.Count;
                present.UnionWith(deferred);
                var ranges=HistoricalCandleBackfillService.MissingRanges(expected,present,chunk.Interval,true,rowCap);
                requests+=ranges.Count;
                if (!execute)
                    foreach(var range in ranges)
                        Console.WriteLine($"RANGE {chunk.Symbol} {(int)chunk.Interval}m {range.From:O} {range.To:O} expected={expected.Count(t=>t>=range.From && t<range.To)}");
            }
            Console.WriteLine($"PLAN {group.Key.Symbol} {(int)group.Key.Interval}m expected={expectedCount} existing={existingCount} missingAfterPilot={missingCount} deferredIndexTail={deferredCount} requests={requests}");
        }
        if (!execute) return 0;
        var auth = new SmartApiAuthenticationService(http,options,TimeProvider.System,NullLogger<SmartApiAuthenticationService>.Instance);
        var session = await auth.GetValidSessionAsync(ct);
        Console.WriteLine($"AUTH_OK expiry={session.ExpiresAtUtc:O}");
        var resolved=(await new BelUniverse(http,options).ResolveAsync(ct)).ToDictionary(x=>x.Symbol);
        foreach(var (symbol,token) in identities) if(resolved[symbol].Token!=token) throw new InvalidDataException("Instrument token changed since pilot.");
        var imported=await repo.UpsertAsync(pilot,ct);
        Console.WriteLine($"PILOT_IMPORT inserted={imported.Inserted} duplicates={imported.SkippedDuplicates}");
        var path=config["MarketData:HistoricalCheckpointPath"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NiftyPrediction","historical-checkpoints");
        var store=new FileHistoricalCheckpointStore(path);
        using var logs=LoggerFactory.Create(b=>b.AddSimpleConsole(o=>{o.TimestampFormat="yyyy-MM-ddTHH:mm:ss.fffZ ";o.UseUtcTimestamp=true;}));
        var client=new SmartApiHistoricalCandleClient(http,auth,new HistoricalRequestRateLimiter(TimeProvider.System),new ExponentialBackoffDelay(TimeProvider.System),options,logs.CreateLogger<SmartApiHistoricalCandleClient>(),new NseCalendar(),new FileHistoricalRawResponseArchive(archiveRoot));
        foreach(var group in plan.Chunks.GroupBy(x=>(x.Symbol,x.Interval)))
        {
            await using var jobDb=new MarketDataDbContext(dbOptions);
            var service=new HistoricalCandleBackfillService(new SmartApiInstrumentResolver(http,options,NullLogger<SmartApiInstrumentResolver>.Instance),client,new EfMarketCandleRepository(jobDb),new EfMarketCollectionStatusStore(jobDb),store);
            var result=await service.RunAsync(new BackfillRequest(group.Key.Symbol,group.Key.Interval,first,last,true,rowCap,true),ct);
            Console.WriteLine($"JOB {group.Key.Symbol} {(int)group.Key.Interval}m status={result.Status} inserted={result.InsertedCandles} duplicates={result.SkippedDuplicates} completed={result.CompletedChunks}/{result.PlannedChunks} failed={result.FailedRequests}");
        }
        Console.WriteLine("COLLECTION_PASS_FINISHED");
        return 0;
    }
}
