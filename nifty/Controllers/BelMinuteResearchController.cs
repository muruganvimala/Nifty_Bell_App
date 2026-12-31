using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;
using System.Text.Json;

namespace NseMcpApi.Controllers;

public sealed class BelMinuteReplayService(BelV2FeatureService features,ObservationProfile profile,
    NseCalendar calendar,TimeProvider clock,IHttpClientFactory clients):ControllerBase
{
    public bool Allowed(DateTimeOffset asOfUtc)=>!profile.Live && asOfUtc.Offset==TimeSpan.Zero && asOfUtc<=clock.GetUtcNow() &&
        calendar.IsTradingDay(NseCalendar.Date(asOfUtc)) && NseCalendar.Contains(asOfUtc.AddMinutes(-1),"BEL",1);

    private async Task<JsonElement> Score(BelFeatureRow row,CancellationToken ct)
    {
        using var client=clients.CreateClient();client.Timeout=TimeSpan.FromSeconds(30);
        using var response=await client.PostAsJsonAsync("http://127.0.0.1:8193/v3/minute-research/predict",new {
            Names=BelFeatureSchema.Fields.Select(f=>f.Name),Row=row,Cohorts=new {},AsOfUtc=row.ObservationUtc,Replay=true},ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken:ct);
    }

    public async Task<object> Session(DateTimeOffset asOfUtc,CancellationToken ct)
    {
        if(!Allowed(asOfUtc))throw new ArgumentException("Offline historical cutoff required");
        var rows=await features.History(asOfUtc,ct);List<JsonElement> predictions=[];
        foreach(var row in rows.Where(r=>r.ObservationUtc<=asOfUtc && r.Source=="SQL_CLOSE_PROXY"))
            predictions.Add(await Score(row,ct));
        return new {Mode="REPLAY",ResearchOnly=true,Decision="NO_TRADE",ModelVersion="BEL-V3-1M-R01",Predictions=predictions};
    }

    public async Task<IActionResult> At(DateTimeOffset asOfUtc,CancellationToken ct)
    {
        if(!Allowed(asOfUtc))
            return BadRequest(new {Status="UNAVAILABLE",Reason="OFFLINE_COMPLETED_MINUTE_REQUIRED",Decision="NO_TRADE"});
        var rows=await features.History(asOfUtc,ct);
        var row=rows.LastOrDefault(r=>r.ObservationUtc==asOfUtc && r.Source=="SQL_CLOSE_PROXY");
        if(row==null)return Ok(new {Status="UNAVAILABLE",Reason="NO_HISTORICAL_FEATURE_ROW",Decision="NO_TRADE"});
        try
        {
            return Ok(await Score(row,ct));
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {return StatusCode(503,new {Status="UNAVAILABLE",Reason="EXPERIMENTAL_SIDECAR_UNAVAILABLE",Decision="NO_TRADE"});}
    }
}

[ApiController,Route("api/bel/v3/minute-research")]
public sealed class BelMinuteResearchController(BelMinuteReplayService replay):ControllerBase
{
    [HttpGet]
    public Task<IActionResult> At([FromQuery]DateTimeOffset asOfUtc,CancellationToken ct)=>replay.At(asOfUtc,ct);
    [HttpGet("session")]
    public async Task<IActionResult> Session([FromQuery]DateOnly tradingDate,CancellationToken ct)
    {
        var close=NseCalendar.Close(tradingDate);
        if(!replay.Allowed(close))return BadRequest(new {Decision="NO_TRADE",Reason="OFFLINE_COMPLETED_SESSION_REQUIRED"});
        return Ok(await replay.Session(close,ct));
    }
}
