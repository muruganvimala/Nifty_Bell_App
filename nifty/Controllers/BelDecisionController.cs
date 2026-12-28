using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NseMcpApi.Hubs;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/bel/v2")]
public sealed class BelDecisionController(BelSignalDecisionService service,BelV2FeatureService features,
    BelFeaturePublisher live,ObservationProfile profile,BelDecisionWorker worker):ControllerBase
{
    [HttpPost("predict")]
    public async Task<IActionResult> Predict([FromBody]SignalQuery q,CancellationToken ct)
    {
        if(!BelSignalDecisionService.Known(q) || q.AsOfUtc?.Offset is {} offset && offset!=TimeSpan.Zero)
            return BadRequest(new {Decision="UNAVAILABLE",Reason="UNKNOWN_TARGET_LABEL_OR_CLOCK"});
        if(q.AsOfUtc==null && (!profile.Live || !worker.Enabled))
            return Ok(BelSignalDecisionService.Missing(q,null,"OBSERVATION_DISABLED"));
        var rows=q.AsOfUtc==null?live.History():await features.History(q.AsOfUtc,ct);
        return Ok(await service.Score(q,rows,ct));
    }

    private async Task<IActionResult> Read(string key,CancellationToken ct)
    {
        if(await service.Report(key,ct) is not {} result)
            return StatusCode(503,new {Decision="UNAVAILABLE",Reason="SIDECAR_UNAVAILABLE"});
        return Ok(new {ResearchOnly=true,Decision="NO_TRADE",ObservationEnabled=worker.Enabled,worker.Drops,Result=result});
    }
    [HttpGet("model-status")] public Task<IActionResult> StatusView(CancellationToken ct)=>Read("model-status",ct);
    [HttpGet("performance")] public Task<IActionResult> Performance(CancellationToken ct)=>Read("performance",ct);
    [HttpGet("calibration")] public Task<IActionResult> Calibration(CancellationToken ct)=>Read("calibration",ct);
}
