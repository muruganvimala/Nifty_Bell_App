using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/bel/v2")]
public sealed class BelRecoveryController(BelMovementService movements,BelBaseFormationService bases,
    RecoveryOptions o,MarketRegimeOptions regimes,ObservationProfile profile,BelRecoveryPublisher live,
    BelMovementPublisher upstream,MovementOptions movementOptions):ControllerBase
{
    [HttpGet("recovery/status")]
    public object StatusView()=>new {Symbol="BEL",ResearchOnly=true,Version=RecoveryRow.Version,o.Enabled,
        Historical=o.Enabled && movementOptions.Enabled && regimes.Enabled && regimes.Historical,
        Live=profile.Live && upstream.Enabled && o.Enabled && o.Live,live.Drops,o.Decline,o.AtrMultiple,o.Recover,
        o.Lifetime,o.Persistence};

    private async Task<RecoveryRow[]> Read(DateTimeOffset? cutoff,CancellationToken ct,string mode="Either")
    {
        if(!o.Enabled) return [];
        if(profile.Live && cutoff==null) return live.History();
        var tracker=new BelRecoveryDetectionService(o,bases,regimes,mode);
        return (await movements.History(cutoff,ct)).Select(x=>tracker.Observe(x,x.DecisionUtc)).ToArray();
    }

    [HttpGet("recovery/history")]
    public async Task<ActionResult<RecoveryRow[]>> History(DateTimeOffset? asOfUtc,CancellationToken ct,string mode="Either")
    {
        if(mode is not ("Either" or "Percent" or "Atr") || mode!="Either" && asOfUtc==null)
            return BadRequest("Use Either or supply asOfUtc with Percent or Atr.");
        return await Read(asOfUtc,ct,mode);
    }
    private async Task<RecoveryRow?> Last(DateTimeOffset? at,CancellationToken ct)=>
        profile.Live && at==null?live.Fresh():(await Read(at,ct)).LastOrDefault();

    [HttpGet("recovery")]
    public async Task<object> Latest(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var r=await Last(asOfUtc,ct);
        return new {ResearchOnly=true,State=r?.State??"UNAVAILABLE",Result=r};
    }
    [HttpGet("base-formation")]
    public async Task<object> Base(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var r=await Last(asOfUtc,ct);
        return new {Symbol="BEL",ResearchOnly=true,State=r?.BaseState??"UNAVAILABLE",r?.ObservationUtc,r?.DecisionUtc,
            r?.DataQuality,r?.EventId,r?.BaseDetectedUtc,r?.BaseConfirmedUtc,r?.Evidence,r?.Conditions,r?.Source};
    }
    [HttpGet("recovery/events")]
    public async Task<RecoveryRow[]> Events(DateTimeOffset? asOfUtc,CancellationToken ct)=>
        (await Read(asOfUtc,ct)).Where(r=>r.Changed || r.BaseChanged).ToArray();

    [HttpGet("recovery/performance")]
    public async Task<object> Performance(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var rows=await Read(asOfUtc,ct);
        var results=from r in rows where r.WarningUtc==r.DecisionUtc
            from h in new[]{3,5,10,15}
            let next=rows.Where(x=>x.ObservationUtc>r.ObservationUtc && x.ObservationUtc<=r.ObservationUtc.AddMinutes(h)).ToArray()
            where next.Length==h && next.All(x=>x.DataQuality=="VALID" && x.Price>0)
            let ret=next[^1].Price/r.Price-1
            group ret by h into g
            select new {Minutes=g.Key,Mature=g.Count(),Hits=g.Count(x=>x>=o.Recover),MeanReturn=g.Average()};
        return new {ResearchOnly=true,Target="CLOSE_FROM_WARNING",o.Recover,Results=results};
    }
}
