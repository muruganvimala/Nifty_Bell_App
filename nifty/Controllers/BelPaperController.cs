using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/paper-trading/bel")]
public sealed class BelPaperController : ControllerBase
{
    private async Task<IActionResult> Read(Func<BelPaperJournal,Task<IActionResult>> read)
    {
        var journal=HttpContext.RequestServices.GetService<BelPaperJournal>();
        if(journal==null) return StatusCode(503,"Market database unavailable.");
        try { return await read(journal); }
        catch(SqlException) { return StatusCode(503,"Paper journal unavailable. Check database and migration."); }
    }

    [HttpGet("signals")]
    public Task<IActionResult> Signals(CancellationToken ct,int take=50,int skip=0,string? signalType=null)
    {
        if(take is <1 or >500 || skip<0) return Task.FromResult<IActionResult>(BadRequest("Invalid pagination."));
        if(signalType?.Length>32) return Task.FromResult<IActionResult>(BadRequest("Invalid signal type."));
        return Read(async j=>Ok(await j.Page(skip,take,signalType).ToListAsync(ct)));
    }

    [HttpGet("signals/latest")]
    public Task<IActionResult> Latest(CancellationToken ct)=>Read(async j=>
        await j.Signals.FirstOrDefaultAsync(ct) is {} row ? Ok(row) : NoContent());

    [HttpGet("performance")]
    public Task<IActionResult> Performance(CancellationToken ct)=>Read(async j=>
        Ok(await BelPaperMetrics.PerformanceAsync(j.Signals.AsAsyncEnumerable(),ct)));

    [HttpGet("coverage")]
    public Task<IActionResult> Coverage(CancellationToken ct)=>Read(async j=>
        Ok(await BelPaperMetrics.CoverageAsync(j.Signals.AsAsyncEnumerable(),ct)));
}
