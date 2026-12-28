using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/bel/v2/features")]
public sealed class BelFeatureController(BelV2FeatureService service,FeatureOptions o,ObservationProfile profile,
    BelFeaturePublisher live,BelMovementPublisher upstream,MarketRegimeOptions regimes,MovementOptions movements):ControllerBase
{
    [HttpGet("schema")]
    public object Schema()=>new {Version=BelFeatureRow.Version,BelFeatureSchema.Fields,BelFeatureSchema.Profiles};

    [HttpGet("status")]
    public object StatusView()=>new {Symbol="BEL",ResearchOnly=true,Version=BelFeatureRow.Version,o.Enabled,
        Historical=o.Enabled && movements.Enabled && regimes.Enabled && regimes.Historical,
        Live=profile.Live && upstream.Enabled && o.Enabled && o.Live,live.Drops};

    private Task<BelFeatureRow[]> Rows(DateTimeOffset? at,CancellationToken ct)=>
        profile.Live && at==null?Task.FromResult(live.History()):service.History(at,ct);
    private async Task<BelFeatureRow?> Latest(DateTimeOffset? at,CancellationToken ct)=>
        profile.Live && at==null?live.Latest():(await Rows(at,ct)).LastOrDefault();

    [HttpGet]
    public async Task<object> Read(DateTimeOffset? asOfUtc,CancellationToken ct,bool session=false)
    {
        if(session) return await Rows(asOfUtc,ct);
        var r=await Latest(asOfUtc,ct);
        return new {ResearchOnly=true,Status=r?.Quality??"UNAVAILABLE",Result=r};
    }
    [HttpGet("availability")]
    public async Task<object> Availability(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var r=await Latest(asOfUtc,ct);
        return new {ResearchOnly=true,r?.DecisionUtc,r?.Clocks,r?.Missing,r?.Reason};
    }
    [HttpGet("coverage")]
    public async Task<object> Coverage(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var rows=await Rows(asOfUtc,ct);
        return new {ResearchOnly=true,Minutes=rows.Length,Eligible=rows.Count(x=>x.Quality=="VALID"),
            Present=BelFeatureSchema.Fields.ToDictionary(f=>f.Name,f=>rows.Count(x=>x.Quality=="VALID" && !x.Missing.ContainsKey(f.Name)))};
    }
    [HttpGet("quality")]
    public async Task<object> Quality(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var rows=await Rows(asOfUtc,ct);
        return new {ResearchOnly=true,Counts=rows.GroupBy(x=>x.Reason??x.Quality).ToDictionary(x=>x.Key,x=>x.Count())};
    }
}
