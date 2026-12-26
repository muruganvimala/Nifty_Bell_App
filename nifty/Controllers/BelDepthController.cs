using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;

namespace NseMcpApi.Controllers;

[ApiController, Route("api/bel/v2/order-book")]
public sealed class BelDepthController(IBelMarketDepthService depth) : ControllerBase
{
    [HttpGet, EndpointSummary("Current BEL five-level book, research imbalance and rolling windows")]
    public BelDepthView Book() => depth.Read();

    [HttpGet("latest"), EndpointSummary("Latest usable snapshot or explicit unavailable state")]
    public BelDepthView Latest() => depth.Read(false);

    [HttpGet("imbalance"), EndpointSummary("Visible OBI and provider total imbalance. Research only, not probabilities.")]
    public BelDepthView Imbalance() => depth.Read(false);

    [HttpGet("statistics"), EndpointSummary("Receipt-time rolling statistics and coverage of the current book")]
    public BelDepthView Statistics() => depth.Read();

    [HttpGet("status"), EndpointSummary("Collector state, freshness, packet counts and quality diagnostics")]
    public BelDepthStatus Status() => depth.Read(false).Status;
}
