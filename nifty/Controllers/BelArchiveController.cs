using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Controllers;

[ApiController,Route("api/bel/v2/archive")]
public sealed class BelArchiveController(IArchiveHealthService service): ControllerBase
{
    [HttpGet("status"),EndpointSummary("Archive envelope counters and writer state")]
    public ArchiveHealth Status()=>service.Health();
    [HttpGet("coverage"),EndpointSummary("Session coverage and missing ranges by dataset")]
    public ActionResult<ArchiveSession[]> Coverage()=>Sessions();
    [HttpGet("sessions"),EndpointSummary("Read-only partition summaries without paths")]
    public ActionResult<ArchiveSession[]> Sessions()
    {
        try { return service.Sessions(); }
        catch(Exception) { return StatusCode(503,"Archive inventory unavailable."); }
    }
    [HttpGet("statistics"),EndpointSummary("Measured storage and projected sessions")]
    public ActionResult<ArchiveStorage> Statistics()
    {
        try { return service.Storage(); }
        catch(Exception) { return StatusCode(503,"Archive storage unavailable."); }
    }
    [HttpGet("health"),EndpointSummary("Queue utilization, pending writes and loss")]
    public ArchiveHealth Health()=>service.Health();
    [HttpGet("integrity"),EndpointSummary("Latest startup verification and integrity problems")]
    public ArchiveHealth Integrity()=>service.Health();
}
