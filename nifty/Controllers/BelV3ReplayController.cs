using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NseMcpApi.Controllers;

public sealed record V3ReplayFrame(BelFeatureRow Feature,V3Observation[] Predictions);
public sealed record V3ReplayResult(string Mode,DateTimeOffset AsOfUtc,string Release,string ModelVersion,
    string[] FeatureNames,V3ReplayFrame[] Frames)
{
    public bool ReplayOnly=>true;
    public bool ResearchOnly=>true;
    public string Decision=>"NO_TRADE";
}

public sealed class BelV3ReplayService(BelV2FeatureService features,BelV3ResearchService model,
    ObservationProfile profile,NseCalendar calendar,TimeProvider clock)
{
    public bool Allowed(DateTimeOffset asOfUtc,string mode)=>!profile.Live && mode is "HISTORICAL" or "REPLAY" &&
        asOfUtc.Offset==TimeSpan.Zero && asOfUtc<=clock.GetUtcNow() && calendar.IsTradingDay(NseCalendar.Date(asOfUtc)) &&
        NseCalendar.Contains(asOfUtc.AddMinutes(-1),"BEL",1);

    public async Task<V3ReplayResult> Run(DateTimeOffset asOfUtc,string mode,bool session,CancellationToken ct)
    {
        if(!Allowed(asOfUtc,mode))throw new ArgumentException("Verified historical completed-minute cutoff required.");
        var rows=await features.History(asOfUtc,ct);
        List<V3ReplayFrame> frames=[];
        // Reuse the exact live cohort selection on each prefix. Earlier scores never see later breaches.
        for(int i=session?0:Math.Max(0,rows.Length-1);i<rows.Length;i++)
        {
            ct.ThrowIfCancellationRequested();
            var row=rows[i];
            if(row.Source!="SQL_CLOSE_PROXY" || row.ObservationUtc>asOfUtc || row.DecisionUtc>asOfUtc ||
                (!session && row.ObservationUtc!=asOfUtc)) continue;
            var cohorts=BelV3ResearchService.Cohorts(rows[..(i+1)]);
            var result=await model.ScoreReplay(row,cohorts,row.ObservationUtc,ct);
            frames.Add(new(row,result.Select(score=>BelV3DecisionWorker.Record(row,score,cohorts[score.Target],clock.GetUtcNow())).ToArray()));
        }
        return new(mode,asOfUtc,BelV3ResearchService.Release,BelV3ResearchService.ModelVersion,
            BelFeatureSchema.Fields.Select(f=>f.Name).ToArray(),frames.ToArray());
    }
}

[ApiController,Route("api/bel/v3/replay")]
public sealed class BelV3ReplayController(BelV3ReplayService replay):ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> At([FromQuery]DateTimeOffset asOfUtc,[FromQuery]string mode="HISTORICAL",CancellationToken ct=default)
    {
        if(!replay.Allowed(asOfUtc,mode))return BadRequest(new {Decision="NO_TRADE",Reason="OFFLINE_HISTORICAL_CUTOFF_REQUIRED"});
        return Ok(await replay.Run(asOfUtc,mode,false,ct));
    }

    [HttpGet("session")]
    public async Task<IActionResult> Session([FromQuery]DateOnly tradingDate,CancellationToken ct=default)
    {
        var close=NseCalendar.Close(tradingDate);
        if(!replay.Allowed(close,"REPLAY"))return BadRequest(new {Decision="NO_TRADE",Reason="COMPLETED_OFFLINE_SESSION_REQUIRED"});
        return Ok(await replay.Run(close,"REPLAY",true,ct));
    }
}
