using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

// Historical replay of a frozen, locally validated SQL export. No provider, SQL or hosted services.
if (args.Length is <2 or >3) throw new ArgumentException("Expected staging directory, API configuration directory and optional trading date.");
var stage = Path.GetFullPath(args[0]);
var configuration = new ConfigurationBuilder().SetBasePath(Path.GetFullPath(args[1]))
    .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Development.json",true).Build();
T Options<T>(string key) where T : new() => configuration.GetSection("BelV2:"+key).Get<T>()??new();
var regime = Options<MarketRegimeOptions>("MarketRegime"); regime.Validate();
var movement = Options<MovementOptions>("Movements"); movement.Validate();
var recovery = Options<RecoveryOptions>("Recovery"); recovery.Validate();
var traps = Options<TrapOptions>("Traps"); traps.Validate();
var features = Options<FeatureOptions>("Features");
if (!regime.Enabled || !regime.Historical || !movement.Enabled || !recovery.Enabled || !traps.Enabled || !features.Enabled)
    throw new InvalidOperationException("Historical feature components are disabled.");
var calendar = new NseCalendar();
var repo = new SnapshotRepository(Path.Combine(stage,"replay.csv"));
var clock = TimeProvider.System;
var service = new BelV2FeatureService(new BelMovementService(repo,new BelMarketRegimeService(repo,clock,regime,
    new BelMarketRegimeCalculator(regime,calendar),calendar),new BelSuddenFallCalculator(movement),new BelSuddenRiseCalculator(movement),calendar,clock,movement,regime),recovery,traps,new BelBaseFormationService(),regime,features);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
File.WriteAllText(Path.Combine(stage,"schema.json"),JsonSerializer.Serialize(new {Version=BelFeatureRow.Version,BelFeatureSchema.Fields,BelFeatureSchema.Profiles},json));
File.WriteAllText(Path.Combine(stage,"feature-settings.json"),JsonSerializer.Serialize(new {regime,movement,recovery,traps,features},json));
var checks = new List<object>();
var days = args.Length==3?repo.Days.Where(d=>d==DateOnly.ParseExact(args[2],"yyyy-MM-dd",CultureInfo.InvariantCulture)).ToArray():repo.Days;
if(days.Length==0) throw new InvalidDataException("Requested trading date absent.");
var selected = new HashSet<DateOnly> {days[0],days[^1],new(2024,3,2),new(2024,5,18),new(2024,7,19),new(2025,7,31),new(2026,8,3),new(2026,11,8),new(2026,12,7)};
foreach(var day in days)
{
    var rows = await service.History(NseCalendar.Close(day),CancellationToken.None);
    var grid = HistoricalCandleBackfillService.ExpectedStarts("BEL",CandleInterval.OneMinute,day,day).Select(t=>t.AddMinutes(1)).ToArray();
    if (!rows.Select(r=>r.DecisionUtc).SequenceEqual(grid)) throw new InvalidDataException($"Replay axis mismatch {day:yyyy-MM-dd}");
    if(selected.Contains(day))
    {
        foreach(var index in new[]{Math.Min(59,grid.Length-1),grid.Length/2,Math.Max(0,grid.Length-16)}.Distinct())
        {
            var cutoff=grid[index];
            var prefix=await service.History(cutoff,CancellationToken.None);
            if(JsonSerializer.Serialize(prefix,json)!=JsonSerializer.Serialize(rows.Take(index+1).ToArray(),json))
                throw new InvalidDataException($"Noncausal prefix {day:yyyy-MM-dd} {cutoff:O}");
            checks.Add(new {day,cutoff,rows=prefix.Length});
        }
    }
    var file=Path.Combine(stage,$"{day:yyyy-MM-dd}.json.gz");
    await using var stream=File.Create(file);
    await using var gz=new GZipStream(stream,CompressionLevel.Fastest);
    await JsonSerializer.SerializeAsync(gz,rows,json);
    if(Array.IndexOf(days,day)%100==0) Console.WriteLine($"Replay {day:yyyy-MM-dd} rows={rows.Length}");
}
File.WriteAllText(Path.Combine(stage,"verified.json"),JsonSerializer.Serialize(checks,json));
Console.WriteLine($"Replay complete {days.Length} sessions, {checks.Count} prefix checks");

sealed class SnapshotRepository : IMarketCandleRepository
{
    private readonly Dictionary<(string,CandleInterval),MarketCandle[]> data;
    public DateOnly[] Days {get;}
    public SnapshotRepository(string path)
    {
        var rows=File.ReadLines(path).Skip(1).Select(line=>
        {
            var c=line.Split(',');
            decimal D(int i)=>decimal.Parse(c[i],CultureInfo.InvariantCulture);
            return new MarketCandle(c[0],(CandleInterval)int.Parse(c[1]),DateTimeOffset.Parse(c[2],CultureInfo.InvariantCulture),D(3),D(4),D(5),D(6),c[7].Length==0?null:D(7),
                c.Length<9 || bool.Parse(c[8]),c.Length<10?CandleDataQuality.HistoricalValidated:(CandleDataQuality)int.Parse(c[9]),
                c.Length<11?0:int.Parse(c[10]));
        }).ToArray();
        data=rows.GroupBy(c=>(c.Symbol,c.Interval)).ToDictionary(g=>g.Key,g=>g.OrderBy(c=>c.StartUtc).ToArray());
        foreach(var array in data.Values) if(array.Select(c=>c.StartUtc).Distinct().Count()!=array.Length) throw new InvalidDataException("Duplicate export slot.");
        Days=data[("BEL",CandleInterval.OneMinute)].Select(c=>NseCalendar.Date(c.StartUtc)).Distinct().ToArray();
    }
    public Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol,CandleInterval interval,DateTimeOffset fromUtc,DateTimeOffset toUtc,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var rows=data.GetValueOrDefault((symbol,interval))??[];
        int Lower(DateTimeOffset t,bool inclusive)
        {
            int lo=0,hi=rows.Length;
            while(lo<hi){int mid=(lo+hi)/2;if(rows[mid].StartUtc<t || !inclusive&&rows[mid].StartUtc==t) lo=mid+1;else hi=mid;}
            return lo;
        }
        return Task.FromResult<IReadOnlyList<MarketCandle>>(rows[Lower(fromUtc,true)..Lower(toUtc,false)]);
    }
    public Task<MarketCandle?> GetLatestAsync(string symbol,CandleInterval interval,CancellationToken ct)=>Task.FromResult(data.GetValueOrDefault((symbol,interval))?.LastOrDefault());
    public Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> candles,CancellationToken ct)=>throw new InvalidOperationException("Read-only snapshot.");
}
