using System.Globalization;
using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;

try
{
    var argsByName=args.Select(s=>s.Split('=',2)).ToDictionary(x=>x[0],x=>x[1],StringComparer.OrdinalIgnoreCase);
    var culture=CultureInfo.InvariantCulture;
    DateTimeOffset? Time(string name)=>argsByName.TryGetValue(name,out var value)?
        DateTimeOffset.Parse(value,culture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal):null;
    var options=new ArchiveOptions{RootPath=argsByName["Root"],CaptureMode=argsByName["Mode"],Enabled=true};
    options.Validate();
    if(bool.Parse(argsByName.GetValueOrDefault("StorageOnly","false")))
    {
        Console.WriteLine(JsonSerializer.Serialize(new BelMarketDataArchiveService(options,new(options)).Storage()));
        return 0;
    }
    var replay=new ArchiveReplay(new(options),new ParquetFiles(options));
    using var stop=new CancellationTokenSource();
    Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop.Cancel();};
    var result=await replay.RunAsync(new(argsByName["Symbol"],DateOnly.ParseExact(argsByName["TradingDate"],
        "yyyy-MM-dd",culture),Time("FromTime"),Time("ToTime"),double.Parse(argsByName.GetValueOrDefault("ReplaySpeed","0"),culture),
        argsByName.GetValueOrDefault("Dataset","all"),bool.Parse(argsByName.GetValueOrDefault("ValidateOnly","false")),
        argsByName.GetValueOrDefault("SessionId"),bool.Parse(argsByName.GetValueOrDefault("Retrospective","false"))),stop.Token);
    Console.WriteLine(JsonSerializer.Serialize(result));
    return result.Mismatches==0?0:2;
}
catch(Exception e)
{
    Console.Error.WriteLine($"Replay rejected ({e.GetType().Name}). Verify selection, completeness and checksums.");
    return 1;
}
