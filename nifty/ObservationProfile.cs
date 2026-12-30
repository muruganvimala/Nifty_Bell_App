using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi;

public sealed record ObservationProfile(string Mode,DateOnly Day,bool Depth,bool Futures,bool Options,bool Archive,
    string Reports,string? StopFile)
{
    public bool Live=>Mode=="LiveObservation";
    public static ObservationProfile Bind(ConfigurationManager c,DateTimeOffset now)
    {
        var mode=c["Observation:Mode"]??"Historical";
        if(mode is not ("Historical" or "Replay" or "LiveObservation")) throw new ArgumentException("Unknown system mode.");
        var live=mode=="LiveObservation";
        bool Approved(string name)=>live && c.GetValue<bool>("Observation:"+name);
        var day=NseCalendar.Date(now);
        if(live && (!Approved("PersistenceApproved") || c["Observation:RegularSession"]!=day.ToString("yyyy-MM-dd")
            || !Approved("PreflightPassed"))) throw new InvalidOperationException("Live session approval missing or expired.");
        var depth=Approved("Depth");
        var futures=Approved("Futures");
        var options=Approved("Options");
        var archive=Approved("Archive");
        var prospective=Approved("Prospective");
        var v3=Approved("V3Prospective");
        if(v3 && (!prospective || day<=BelV3ResearchService.Freeze && !c.GetValue<bool>("Observation:BindingOnly")))
            throw new InvalidOperationException("V3 observation requires approved prospective capture on a post-freeze date.");
        if(prospective && !(archive && depth)) throw new ArgumentException("Prospective capture requires approved depth and archive.");
        if(archive && !depth && !futures && !options) throw new ArgumentException("No archive source selected.");
        var p=new ObservationProfile(mode,day,depth,futures,options,archive,
            c["Observation:Reports"]??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NiftySystem","reports"),
            c["Observation:StopFile"]);
        Dictionary<string,string?> values=new();
        void Flag(string key,bool value)=>values[key]=value.ToString();
        Flag("SmartApi:HostedCollectorEnabled",live);
        Flag("SmartApi:LiveCollectorEnabled",live);
        Flag("MarketData:AngelOne:LiveCollectorEnabled",live);
        if(live) Flag("Bel:PaperTradingEnabled",true);
        Flag("Bel:LiveEnabled",live);
        foreach(var key in new[]{"MarketDepth","OrderFlow","Liquidity","Derivatives"})
        {
            var enabled=key=="Derivatives"?futures||options:depth;
            Flag($"BelV2:{key}:Enabled",enabled);
            Flag($"BelV2:{key}:EnableSignalR",enabled);
        }
        Flag("BelV2:Derivatives:EnableFutures",futures||!options);
        Flag("BelV2:Derivatives:EnableOptions",options||!futures);
        Flag("BelV2:Derivatives:EnableGreeks",false);
        Flag("BelV2:Derivatives:EnableArchive",archive && (futures||options));
        Flag("BelV2:Archive:Enabled",archive);
        foreach(var key in new[]{"MarketRegime","Movements","Recovery","Traps","Features"})
        {
            Flag($"BelV2:{key}:Live",prospective);
            Flag($"BelV2:{key}:Archive",prospective);
            Flag($"BelV2:{key}:SignalR",prospective);
        }
        Flag("BelV2:Decisions:Observe",prospective);
        Flag("BelV2:Decisions:SignalR",prospective);
        Flag("BelV3:Decisions:Observe",v3);
        Flag("BelV3:Decisions:SignalR",v3);
        if(archive) values["BelV2:Archive:CaptureMode"]="live";
        if(live)
        {
            values["MLInference:BaseUrl"]="http://127.0.0.1:8000/";
            values["MLInference:BelBaseUrl"]="http://127.0.0.1:8188/";
            values["MLInference:BelMinuteBaseUrl"]="http://127.0.0.1:8190/";
        }
        c.AddInMemoryCollection(values);
        return p;
    }

    public async Task VerifyAsync(IServiceProvider services)
    {
        using var scope=services.CreateScope();
        var sp=scope.ServiceProvider;
        var db=sp.GetRequiredService<MarketDataDbContext>();
        await db.Database.OpenConnectionAsync();
        using var cmd=db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText="SELECT CASE WHEN @@SERVERNAME=N'DESKTOP-8IQS2SO\\SQLEXPRESS123' AND DB_NAME()=N'NiftyMarketData' THEN 1 ELSE 0 END";
        if(!Equals(await cmd.ExecuteScalarAsync(),1) ||
            !db.Database.GetMigrations().SequenceEqual(await db.Database.GetAppliedMigrationsAsync()) ||
            db.Database.GetMigrations().Count()!=6) throw new InvalidOperationException("SQL target or migration mismatch.");
        var opts=sp.GetRequiredService<IOptions<SmartApiOptions>>().Value;
        var secrets=new ConfigurationBuilder().AddUserSecrets<ObservationProfile>().Build();
        if(secrets.GetConnectionString("MarketData")!=sp.GetRequiredService<IConfiguration>().GetConnectionString("MarketData"))
            throw new InvalidOperationException("SQL configuration mismatch.");
        var credentials=new Dictionary<string,string>{{"ApiKey",opts.ApiKey},{"ClientCode",opts.ClientCode},
            {"Pin",opts.Pin},{"TotpSecret",opts.TotpSecret}};
        bool configured=credentials.All(k=>!string.IsNullOrWhiteSpace(k.Value) && secrets["MarketData:AngelOne:"+k.Key]==k.Value);
        if(configured) _=TotpCodeGenerator.Generate(opts.TotpSecret,DateTimeOffset.UtcNow);
        if(Live && (NseCalendar.Kind(Day) is "muhurat" or "budget" or "diwali25" || !configured || !sp.GetRequiredService<NseCalendar>().IsTradingDay(Day) ||
            DateTimeOffset.UtcNow>=NseCalendar.Close(Day) ||
            opts.BaseUrl.TrimEnd('/')!="https://apiconnect.angelone.in" ||
            opts.WebSocketUrl!="wss://smartapisocket.angelone.in/smart-stream" ||
            opts.InstrumentMasterUrl is not ("https://margincalculator.angelbroking.com/OpenAPI_File/files/OpenAPIScripMaster.json" or
            "https://margincalculator.angelone.in/OpenAPI_File/files/OpenAPIScripMaster.json") ||
            new[]{opts.ClientLocalIp,opts.ClientPublicIp,opts.MacAddress}.Any(string.IsNullOrWhiteSpace)))
            throw new InvalidOperationException("Session or provider preflight failed.");
        if(Live)
        {
            Probe(Reports,1);
            var a=sp.GetRequiredService<ArchiveOptions>();
            if(Archive)
            {
                ArchiveManifests.Check(a.RootPath);
                Probe(a.RootPath,Math.Max(5,a.MinimumFreeDiskGB));
            }
        }
        Console.WriteLine($"SQL verified. Six migrations. Credential presence and TOTP configuration: {configured}. Mode: {Mode}.");
    }

    private static void Probe(string path,int minGB)
    {
        if(!Path.IsPathFullyQualified(path) || new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace<minGB*1073741824L)
            throw new IOException("Storage unavailable.");
        Directory.CreateDirectory(path);
        using var probe=new FileStream(Path.Combine(path,Guid.NewGuid()+".probe"),FileMode.CreateNew,FileAccess.Write,
            FileShare.None,1,FileOptions.DeleteOnClose);
        probe.WriteByte(1);
    }
}
