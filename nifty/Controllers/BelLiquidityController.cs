using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Controllers;

[ApiController, Route("api/bel/v2/liquidity")]
public sealed class BelLiquidityController(ILiquidityReader reader) : ControllerBase
{
    private LiquidityView Current()=>reader.ReadLiquidity() with { History=[] };

    [HttpGet, EndpointSummary("BEL research liquidity, windows and active events. Null latest when unavailable.")]
    public LiquidityView Liquidity()=>Current();

    [HttpGet("latest"), EndpointSummary("Aligned quote and order flow, including observation availability")]
    public LiquidityView Latest()=>Current();

    [HttpGet("disappearance"), EndpointSummary("Visible depth reductions and price matching in latest.snapshot.bid and ask")]
    public LiquidityView Disappearance()=>Current();

    [HttpGet("replenishment"), EndpointSummary("Best-price refill measurements under each side's replenishment")]
    public LiquidityView Replenishment()=>Current();

    [HttpGet("absorption"), EndpointSummary("Quote-only buying and selling candidates and lifecycle timestamps")]
    public LiquidityView Absorption()=>Current();

    [HttpGet("vacuum"), EndpointSummary("Experimental classification, conditions and severity points")]
    public LiquidityView Vacuum()=>Current();

    [HttpGet("divergence"), EndpointSummary("Contemporaneous observations in latest.divergences")]
    public LiquidityView Divergence()=>Current();

    [HttpGet("events"), EndpointSummary("Active events and bounded closed event history")]
    public LiquidityView Events()=>reader.ReadLiquidity();

    [HttpGet("status"), EndpointSummary("Research availability, data freshness and diagnostic counters")]
    public LiquidityStatus Status()=>reader.ReadLiquidity().Status;
}
