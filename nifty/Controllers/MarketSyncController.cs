using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NseMcpApi.Hubs;
using System.Net;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/market/sync")]
public sealed class MarketSyncController(MarketSyncPlanner planner,IMarketSyncStore store,MarketSyncWorker worker):ControllerBase
{
    public sealed record Authorization(string PreviewId="",bool Authorized=false,bool RegisteredIpConfirmed=false);
    private bool LocalRequest()
    {
        var ip=HttpContext.Connection.RemoteIpAddress;
        if(ip==null||!IPAddress.IsLoopback(ip))return false;
        if(!Request.Headers.TryGetValue("Origin",out var origin))return true;
        return Uri.TryCreate(origin,UriKind.Absolute,out var uri)&&uri.IsLoopback&&uri.Scheme is "http" or "https"&&uri.Port is 4200 or 5193;
    }
    [HttpPost("preview")]
    public async Task<IActionResult> Preview(MarketSyncRequest request,CancellationToken ct)
    {
        if(!LocalRequest())return StatusCode(403,new{message="Market sync is restricted to this computer."});
        try{return Ok(await planner.Preview(request,ct));}
        catch(ArgumentException e){return BadRequest(new{message=e.Message});}
        catch(System.Data.Common.DbException){return StatusCode(503,new{message="SQL coverage is unavailable. No collection was started."});}
        catch(IOException){return StatusCode(503,new{message="Sync checkpoint storage is unavailable. No collection was started."});}
    }
    [HttpGet("jobs")]
    public async Task<IActionResult> History(CancellationToken ct)=>Ok(await store.History(ct));
    [HttpGet("status")]
    public IActionResult Status()=>Ok(worker.Status);
    [HttpPost("jobs")]
    public Task<IActionResult> Start(Authorization request,CancellationToken ct)=>Authorize(request,null,ct);
    [HttpPost("jobs/{id}/resume")]
    public Task<IActionResult> Resume(string id,Authorization request,CancellationToken ct)=>Authorize(request,id,ct);
    private async Task<IActionResult> Authorize(Authorization request,string? id,CancellationToken ct)
    {
        if(!LocalRequest())return StatusCode(403,new{message="Historical provider access and SQL repair require a local authorized request."});
        try{return Accepted(await worker.Start(request.PreviewId,request.Authorized,request.RegisteredIpConfirmed,ct,id));}
        catch(ArgumentException e){return BadRequest(new{message=e.Message});}
        catch(InvalidOperationException e){return Conflict(new{message=e.Message});}
        catch(IOException){return StatusCode(503,new{message="Sync storage unavailable; review job history before retrying."});}
    }
    [HttpPost("jobs/{id}/cancel")]
    public async Task<IActionResult> Cancel(string id,CancellationToken ct)
    {
        if(!LocalRequest())return StatusCode(403);
        try{await worker.Cancel(id,ct);return Accepted();}catch(ArgumentException e){return BadRequest(new{message=e.Message});}
    }
}
