using System.Text.Json;
using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Hubs;

// Shares finalized feature publication. No provider connection, candle writes or polling loop.
public sealed class BelMinuteLiveWorker(ObservationProfile profile,IConfiguration config,IHttpClientFactory clients,
    BelMarketDataArchiveService archive,IHubContext<MarketHub> hub,TimeProvider clock):BackgroundService
{
    public const string Release="bb1e204c71c3132ffe5056e9b2807e3697f9da5db069d620533dce14015d10a8";
    public const string Version="BEL-V3-1M-R01";
    readonly Channel<(BelFeatureRow Row,string Segment)> queue=Channel.CreateBounded<(BelFeatureRow,string)>(16);
    readonly object gate=new();
    JsonElement? latest;
    long dropped,recorded,sent,scored;
    private string? startupReason;
    private volatile bool ready;
    DateTimeOffset? last;
    public bool Enabled=>profile.Live&&profile.Archive&&archive.Enabled&&config["BelV3:Minute:ApprovedDay"]==profile.Day.ToString("yyyy-MM-dd");
    public object Stats=>new{Enabled,Dropped=Interlocked.Read(ref dropped),Recorded=Interlocked.Read(ref recorded),
        Sent=Interlocked.Read(ref sent),Scored=Interlocked.Read(ref scored),Pending=queue.Reader.Count,Ready=ready,StartupReason=startupReason,Release,ModelVersion=Version,ResearchOnly=true,Decision="NO_TRADE"};
    public object Latest {get{lock(gate)return latest is {} value?(object)value:new{Status="UNAVAILABLE",Reason=startupReason??(Enabled?"AWAITING_FINALIZED_FEATURE":"PROSPECTIVE_OBSERVATION_NOT_ENABLED"),ResearchOnly=true,Decision="NO_TRADE",ModelVersion=Version,Predictions=Array.Empty<object>()};}}
    public static bool Eligible(BelFeatureRow r,DateOnly day,DateTimeOffset now)=>r.Source=="LIVE_OBSERVATION"&&r.Quality=="VALID"&&
        r.Values.Length==BelFeatureSchema.Fields.Length&&NseCalendar.Date(r.ObservationUtc)==day&&
        NseCalendar.Contains(r.ObservationUtc.AddMinutes(-1),"BEL",1)&&r.ObservationUtc<=r.AvailableAtUtc&&
        r.AvailableAtUtc<=r.DecisionUtc&&r.DecisionUtc<=now&&now-r.ObservationUtc<TimeSpan.FromMinutes(1);
    public void Offer(BelFeatureRow row,string segment){if(Enabled&&ready&&!queue.Writer.TryWrite((row,segment)))Interlocked.Increment(ref dropped);}
    public override async Task StopAsync(CancellationToken ct)
    {
        queue.Writer.TryComplete();
        try{if(ExecuteTask!=null)await ExecuteTask.WaitAsync(ct);}finally{await base.StopAsync(ct);}
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if(!Enabled)return;
        var root=config["BelV3:Minute:ArtifactPath"]??@"D:\Personal\Project_tut\NiftyLightGBM_App\models\bel_v3_experiments\MINUTE-R02-01";
        Dictionary<string,string?> hashes;
        try
        {
            if(archive.Sessions().Any(s=>s.Dataset=="bel_v3_minute_decisions"&&s.Date==profile.Day.ToString("yyyy-MM-dd")))
            {startupReason="SAME_DAY_RESTART_REQUIRES_REVIEW";return;}
            var digest=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(root,"manifest.json"),ct))).ToLowerInvariant();
            if(digest!=Release)throw new InvalidDataException("Unverified experimental minute release");
            using var plans=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root,"plans.json"),ct));
            hashes=plans.RootElement.EnumerateObject().ToDictionary(x=>x.Name,x=>x.Value.GetProperty("modelHash").GetString());
            if(hashes.Count!=10)throw new InvalidDataException("Unexpected experimental plan count");
            ready=true;
        }
        catch(Exception)when(!ct.IsCancellationRequested){startupReason="EXPERIMENTAL_RELEASE_UNAVAILABLE_OR_UNVERIFIED";Interlocked.Increment(ref dropped);return;}
        await foreach(var (row,segment) in queue.Reader.ReadAllAsync(ct))
        {
            if(NseCalendar.Date(row.ObservationUtc)!=profile.Day||last>=row.ObservationUtc)continue;
            last=row.ObservationUtc;
            object Missing(string reason)=>new{Status="UNAVAILABLE",Reason=reason,ModelVersion=Version,Release,
                TimestampUtc=row.ObservationUtc,AvailableAtUtc=row.AvailableAtUtc,RecordedAtUtc=clock.GetUtcNow(),
                DataQuality=row.Quality,Source=row.Source,ResearchOnly=true,Decision="NO_TRADE",Replay=false,
                Predictions=hashes.Select(x=>new{Target=x.Key,ModelHash=x.Value,Status="UNAVAILABLE",Reason=reason,Probabilities=(object?)null})};
            JsonElement result;
            try
            {
                if(!Eligible(row,profile.Day,clock.GetUtcNow()))result=JsonSerializer.SerializeToElement(Missing(row.Reason??"INVALID_OR_STALE_FEATURES"),new JsonSerializerOptions(JsonSerializerDefaults.Web));
                else
                {
                    using var http=clients.CreateClient();http.Timeout=TimeSpan.FromSeconds(10);
                    using var response=await http.PostAsJsonAsync("http://127.0.0.1:8193/v3/minute-research/predict",new{Names=BelFeatureSchema.Fields.Select(f=>f.Name),Row=row,Cohorts=new{},AsOfUtc=clock.GetUtcNow(),Replay=false},ct);
                    response.EnsureSuccessStatusCode();result=await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken:ct);
                    if(result.GetProperty("status").GetString()=="RESEARCH_ONLY")
                    {
                        if(result.GetProperty("release").GetString()!=Release||result.GetProperty("modelVersion").GetString()!=Version||result.GetProperty("decision").GetString()!="NO_TRADE"||result.GetProperty("timestampUtc").GetDateTimeOffset()!=row.ObservationUtc||clock.GetUtcNow()-row.ObservationUtc>=TimeSpan.FromMinutes(1))throw new InvalidDataException("Unverified minute response");
                        var predictions=result.GetProperty("predictions").EnumerateArray().ToArray();
                        if(predictions.Length!=10||predictions.Select(p=>p.GetProperty("target").GetString()).Distinct().Count()!=10)throw new InvalidDataException("Plan coverage mismatch");
                        foreach(var p in predictions)
                        {
                            if(!hashes.TryGetValue(p.GetProperty("target").GetString()!,out var expected)||expected!=p.GetProperty("modelHash").GetString())throw new InvalidDataException("Model hash mismatch");
                            if(p.GetProperty("probabilities").ValueKind==JsonValueKind.Object)
                            {
                                var ps=p.GetProperty("probabilities").EnumerateObject().Select(x=>x.Value.GetDouble()).ToArray();
                                if(ps.Length<2||ps.Any(x=>!double.IsFinite(x)||x<0||x>1)||Math.Abs(ps.Sum()-1)>.000001)throw new InvalidDataException("Invalid probabilities");
                            }
                        }
                        Interlocked.Add(ref scored,predictions.Count(p=>p.GetProperty("status").GetString()=="RESEARCH_ONLY"));
                    }
                }
            }
            catch(Exception)when(!ct.IsCancellationRequested){result=JsonSerializer.SerializeToElement(Missing("EXPERIMENTAL_SERVICE_OR_RESPONSE_UNAVAILABLE"),new JsonSerializerOptions(JsonSerializerDefaults.Web));}
            var now=clock.GetUtcNow();
            if(!archive.TryAppend(new(null,null,null,null,null,[],now,Regime:new("bel_v3_minute_decisions",row.ObservationUtc,now,row.Quality,row.Source,segment,result,row.Reason)))){Interlocked.Increment(ref dropped);continue;}
            Interlocked.Increment(ref recorded);lock(gate)latest=result.Clone();
            try{await hub.Clients.Group(MarketHub.BelGroup).SendAsync("BelV3MinuteResearchDecision",result,ct);Interlocked.Increment(ref sent);}
            catch(Exception)when(!ct.IsCancellationRequested){Interlocked.Increment(ref dropped);}
        }
    }
}
