using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

if(args.Length!=3)throw new ArgumentException("Use archive-root output-root trading-date");
string source=Path.GetFullPath(args[0]),output=Path.GetFullPath(args[1]);
if(output.StartsWith(source,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Separate output archive required");
var day=DateOnly.ParseExact(args[2],"yyyy-MM-dd");
var today=NseCalendar.Date(DateTimeOffset.UtcNow);
if(day>=today && DateTimeOffset.UtcNow<NseCalendar.Close(day).AddMinutes(30))
    throw new InvalidOperationException("Current-day inspection requires post-close shutdown and archive drain");
if(day>=today)
{
    var state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NiftySystem","owned.json");
    if(File.Exists(state))throw new InvalidOperationException("Current-day observation ownership must be released after shutdown");
}
var inputOptions=new ArchiveOptions{RootPath=source,CaptureMode="live"};
var manifests=new ArchiveManifests(inputOptions);
var selected=manifests.Scan().Where(x=>x.Manifest.TradingDate==day.ToString("yyyy-MM-dd")).ToArray();
if(selected.Length==0 || selected.Any(x=>x.Manifest.CompletionStatus=="WRITING"))throw new InvalidOperationException("Closed source archives required");
var before=selected.ToDictionary(x=>Path.Combine(x.Directory,"manifest.json"),x=>File.ReadAllBytes(Path.Combine(x.Directory,"manifest.json")));
var engine=new BelMicrostructureFeatureService(new());
List<BelMicrostructureSnapshot> snapshots=[];
var result=await new ArchiveReplay(manifests,new ParquetFiles(inputOptions)).RunAsync(
    new("BEL",day,Retrospective:true),micro:engine,observe:snapshots.Add);
var settings=new ArchiveOptions{RootPath=output,CaptureMode="replay",Enabled=true};
var target=new ArchiveManifests(settings);var writer=new ParquetFiles(settings);
string session=Guid.NewGuid().ToString("N");
var manifest=new ArchiveManifest{TradingDate=day.ToString("yyyy-MM-dd"),Dataset="bel_microstructure_features",
    SessionId=session,CaptureMode="replay",CompressionType="Zstd",FeatureVersion=BelMicrostructureSnapshot.FeatureVersion};
string folder=target.DirectoryFor(manifest);Directory.CreateDirectory(folder);
foreach(var batch in snapshots.Chunk(1000))
{
    ArchiveRow[] rows=batch.Select(f=>(ArchiveRow)new RegimeRow{Dataset=manifest.Dataset,Symbol="BEL",TradingDate=manifest.TradingDate,
        SessionId=session,SnapshotId=Guid.NewGuid().ToString("N"),CaptureMode="replay",IsSynthetic=false,DataQuality=f.Quality,
        FeatureVersion=f.Version,SchemaVersion=1,Source="GENUINE_DEPTH_RETROSPECTIVE_RECONSTRUCTION",ContinuitySegmentId=f.SegmentId,
        TimestampUtc=ArchiveMapping.Stamp(f.ObservationUtc),ExchangeTimestampUtc=ArchiveMapping.Stamp(f.ObservationUtc),
        ReceivedTimestampUtc=ArchiveMapping.Stamp(f.ReceivedUtc),AvailableAtUtc=ArchiveMapping.Stamp(f.AvailableAtUtc),Payload=JsonSerializer.Serialize(f)}).ToArray();
    manifest.Files.Add(await writer.WriteAsync(folder,"part-"+Guid.NewGuid().ToString("N")+".parquet",rows,default));
}
manifest.CompletionStatus="COMPLETED";target.Save(folder,manifest);
foreach(var (file,bytes) in before)if(!File.ReadAllBytes(file).SequenceEqual(bytes))throw new IOException("Source manifest changed during replay");
File.WriteAllText(Path.Combine(folder,"replay-summary.json"),JsonSerializer.Serialize(new {result,SnapshotCount=snapshots.Count,
    Segments=snapshots.Select(s=>s.SegmentId).Distinct().Count(),SourceManifestsUnchanged=true,ResearchOnly=true,Decision="NO_TRADE"}));
Console.WriteLine(JsonSerializer.Serialize(new {Snapshots=snapshots.Count,Directory=folder,result.OfiComparisons,result.LiquidityEvents}));
