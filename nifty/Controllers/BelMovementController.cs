using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/bel/v2")]
public sealed class BelMovementController(BelMovementService service,MovementOptions o,
    ObservationProfile profile,BelMovementPublisher live):ControllerBase
{
    [HttpGet("movements/status")]
    public object StatusView()=>new {Symbol="BEL",ResearchOnly=true,Version=MovementRow.Version,o.Enabled,
        Live=profile.Live && live.Enabled,live.Drops,o.Watch,o.Warning,o.Strong,o.Persistence,o.Cooldown,o.Move,o.Confirm};

    [HttpGet("movements/history")]
    public Task<MovementRow[]> History(DateTimeOffset? asOfUtc,CancellationToken ct)=>
        profile.Live && asOfUtc==null?Task.FromResult(live.History()):service.History(asOfUtc,ct);

    private async Task<MovementRow?> Last(DateTimeOffset? at,CancellationToken ct)=>
        profile.Live && at==null?live.Fresh():(await History(at,ct)).LastOrDefault();

    [HttpGet("movements/latest")]
    public async Task<object> Latest(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var row=await Last(asOfUtc,ct);
        return new {ResearchOnly=true,Status=row?.DataQuality??"UNAVAILABLE",Result=row};
    }
    private async Task<object> Side(bool up,DateTimeOffset? at,CancellationToken ct)
    {
        var r=await Last(at,ct);
        var s=up?r?.Rise:r?.Fall;
        return new {Symbol="BEL",ResearchOnly=true,Direction=up?"RISE":"FALL",Stage=s?.Stage??"UNAVAILABLE",
            s?.Score,s?.Triggered,s?.Conflicts,s?.EventState,s?.EventId,s?.WarningCreatedUtc,s?.DetectedUtc,s?.ConfirmedUtc,
            r?.ObservationUtc,r?.AvailableAtUtc,r?.DecisionUtc,r?.Availability,r?.Source,r?.DataQuality,r?.MissingReason};
    }
    [HttpGet("sudden-fall")]
    public Task<object> Fall(DateTimeOffset? asOfUtc,CancellationToken ct)=>Side(false,asOfUtc,ct);
    [HttpGet("sudden-rise")]
    public Task<object> Rise(DateTimeOffset? asOfUtc,CancellationToken ct)=>Side(true,asOfUtc,ct);
    [HttpGet("movements/events")]
    public async Task<object> Events(DateTimeOffset? asOfUtc,CancellationToken ct)=>
        (await History(asOfUtc,ct)).SelectMany(r=>new[]{r.Fall,r.Rise}.Where(s=>s.Changed)
            .Select(s=>new {r.ObservationUtc,r.DecisionUtc,r.DataQuality,r.ResearchOnly,Signal=s}));
    [HttpGet("movements/performance")]
    public async Task<object> Performance(DateTimeOffset? asOfUtc,CancellationToken ct)
    {
        var rows=await History(asOfUtc,ct);
        var outcomes=from r in rows where r.Features!=null
            from s in new[]{r.Fall,r.Rise} where s.WarningCreatedUtc==r.DecisionUtc && s.EventState=="WARNING"
            from h in new[]{1,3,5,10}
            let next=rows.Where(x=>x.ObservationUtc>r.ObservationUtc && x.ObservationUtc<=r.ObservationUtc.AddMinutes(h)).ToArray()
            where next.Length==h && next.All(x=>x.Features!=null)
            let move=(next[^1].Features!.Indicators.Close/r.Features!.Indicators.Close-1)*(s.Direction=="RISE"?1:-1)
            group move by new {s.Direction,Horizon=h} into g
            select new {g.Key.Direction,g.Key.Horizon,MatureWarnings=g.Count(),Hits=g.Count(x=>x>=o.Confirm),Mean=g.Average()};
        return new {ResearchOnly=true,Target="CLOSE",Threshold=o.Confirm,Observations=rows.Length,Outcomes=outcomes};
    }
}
