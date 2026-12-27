using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Controllers;

[ApiController, Route("api/bel/v2/order-flow")]
public sealed class BelOrderFlowController(IOrderFlowReader reader) : ControllerBase
{
    [HttpGet, EndpointSummary("BEL snapshot-based order flow, research only. Unavailable books return null latest.")]
    public FlowView Flow() => reader.ReadFlow();

    [HttpGet("latest"), EndpointSummary("Last continuous best-quote comparison and experimental matched levels")]
    public FlowView Latest() => reader.ReadFlow();

    [HttpGet("statistics"), EndpointSummary("Receipt-time windows ending at the latest accepted quote")]
    public FlowView Statistics() => reader.ReadFlow();

    [HttpGet("acceleration"), EndpointSummary("Elapsed-time differences in latest.dynamics, null without enough history")]
    public FlowView Acceleration() => reader.ReadFlow();

    [HttpGet("divergence"), EndpointSummary("Research observations in latest.dynamics.divergenceCandidates")]
    public FlowView Divergence() => reader.ReadFlow();

    [HttpGet("status"), EndpointSummary("OFI availability, depth quality, research classification and processing diagnostics")]
    public FlowStatus Status() => reader.ReadFlow().Status;
}
