using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/bel/v2/regime")]
public sealed class BelRegimeController(BelMarketRegimeService service,MarketRegimeOptions options,
    BelRegimePublisher live,ObservationProfile profile):ControllerBase
{
    [HttpGet("status")]
    public object StatusView()=>new {Symbol="BEL",ResearchOnly=true,options.Enabled,options.Historical,
        Live=profile.Live && options.Enabled && options.Live,options.Warmup,options.Persistence,
        Version=BelMarketRegimeResult.Version,live.State,live.Drops};
    private async Task<BelMarketRegimeResult[]> Rows(DateTimeOffset? asOfUtc,CancellationToken ct)=>
        asOfUtc==null && profile.Live?live.History():await service.History(asOfUtc,ct);
    [HttpGet, HttpGet("latest")]
    public async Task<object> Latest(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var r=profile.Live && asOfUtc==null?live.Fresh():(await Rows(asOfUtc,ct)).LastOrDefault();
        return new {ResearchOnly=true,Status=r?.DataQuality??(options.Enabled?"UNAVAILABLE":"DISABLED"),Result=r};
    }
    [HttpGet("features")]
    public async Task<object> Features(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var r=profile.Live && asOfUtc==null?live.Fresh():(await Rows(asOfUtc,ct)).LastOrDefault();
        return new {ResearchOnly=true,r?.TimestampUtc,r?.Source,r?.DataQuality,r?.Features,r?.Advanced,r?.Availability};
    }
    [HttpGet("history")]
    public Task<BelMarketRegimeResult[]> History(DateTimeOffset? asOfUtc,CancellationToken ct)=>Rows(asOfUtc,ct);
    [HttpGet("transitions")]
    public async Task<RegimeTransition[]> Transitions(DateTimeOffset? asOfUtc,CancellationToken ct)=>
        (await Rows(asOfUtc,ct)).SelectMany(x=>x.Transitions).ToArray();
    [HttpGet("performance")]
    public async Task<object> Performance(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var rows=await Rows(asOfUtc,ct);
        var valid=rows.Where(x=>x.Features!=null).ToArray();
        return new {ResearchOnly=true,Total=rows.Length,Valid=valid.Length,Changes=valid.Sum(x=>x.Transitions.Length),
            Trend=valid.GroupBy(x=>x.Regime.Trend).ToDictionary(g=>g.Key,g=>g.Count()),
            Volatility=valid.GroupBy(x=>x.Regime.Volatility).ToDictionary(g=>g.Key,g=>g.Count()),
            Structure=valid.GroupBy(x=>x.Regime.Structure).ToDictionary(g=>g.Key,g=>g.Count()),
            FiveMinuteOutcomes=valid.Where((x,i)=>i+5<valid.Length && valid[i+5].TimestampUtc==x.TimestampUtc.AddMinutes(5))
                .GroupBy(x=>x.Regime.Trend).Select(g=>new {Trend=g.Key,Windows=g.Count(),
                    MeanReturn=g.Average(x=>valid.Single(y=>y.TimestampUtc==x.TimestampUtc.AddMinutes(5)).Features!.Close/x.Features!.Close-1)})};
    }
}
