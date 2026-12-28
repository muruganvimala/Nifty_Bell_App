using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/bel/v2/traps")]
public sealed class BelTrapController(BelMovementService movements,TrapOptions o,MarketRegimeOptions regimes,
    ObservationProfile profile,BelTrapPublisher live,BelMovementPublisher upstream,MovementOptions movementOptions):ControllerBase
{
    [HttpGet("status")]
    public object StatusView()=>new {Symbol="BEL",ResearchOnly=true,Version=TrapRow.Version,o.Enabled,
        Historical=o.Enabled && movementOptions.Enabled && regimes.Enabled && regimes.Historical,
        Live=profile.Live && upstream.Enabled && o.Enabled && o.Live,live.Drops,o.BreachFraction,o.BreachAtr,
        o.TargetFraction,o.TargetAtr,o.VolumeMultiple,o.ExpiryMinutes,o.Persistence};

    [HttpGet("history")]
    public async Task<TrapRow[]> History(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        if(!o.Enabled) return [];
        if(profile.Live && asOfUtc==null) return live.History();
        var tracker=new BelBreakoutTrapService(o,regimes);
        return (await movements.History(asOfUtc,ct)).Select(x=>tracker.Observe(x,x.DecisionUtc)).ToArray();
    }
    [HttpGet,HttpGet("latest")]
    public async Task<object> Latest(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var row=profile.Live && asOfUtc==null?live.Fresh():(await History(asOfUtc,ct)).LastOrDefault();
        return new {ResearchOnly=true,Status=row?.Status??"UNAVAILABLE",Result=row};
    }
    [HttpGet("events")]
    public async Task<object> Events(DateTimeOffset? asOfUtc,CancellationToken ct)=>
        (await History(asOfUtc,ct)).SelectMany(r=>r.Events.Where(e=>e.Changed)
            .Select(e=>new {r.DecisionUtc,r.DataQuality,r.Source,r.ResearchOnly,Event=e}));

    [HttpGet("performance")]
    public async Task<object> Performance(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var rows=await History(asOfUtc,ct);
        var results=from r in rows from e in r.Events where e.BreachUtc==r.ObservationUtc
            from h in new[]{3,5,10,15}
            let next=rows.Where(x=>x.ObservationUtc>r.ObservationUtc && x.ObservationUtc<=r.ObservationUtc.AddMinutes(h)).ToArray()
            where next.Length==h && next.All(x=>x.DataQuality=="VALID" && x.Close>0)
            let distance=(next[^1].Close-e.Level)*(e.Direction=="UP"?1:-1)
            group new {distance,e} by new {e.Mode,e.Direction,Horizon=h} into g
            select new {g.Key.Mode,g.Key.Direction,g.Key.Horizon,Breaches=g.Count(),
                Continued=g.Count(x=>x.distance>=x.e.TargetDistance),Failed=g.Count(x=>x.distance<=-x.e.TargetDistance)};
        return new {ResearchOnly=true,Population="All mature breaches",Results=results};
    }
}
