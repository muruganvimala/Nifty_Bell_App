using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Controllers;

// Keep the original plural and numeric query values alongside the dashboard spelling.
public enum CandleQueryInterval
{
    OneMinute = (int)CandleInterval.OneMinute,
    FiveMinute = (int)CandleInterval.FiveMinutes,
    FiveMinutes = FiveMinute
}

[ApiController]
[Route("api/market/candles")]
public sealed class MarketCandlesController(IServiceProvider services) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string symbol, [FromQuery] CandleQueryInterval interval,
        [FromQuery] DateTimeOffset fromUtc, [FromQuery] DateTimeOffset toUtc,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(symbol) || fromUtc.Offset != TimeSpan.Zero || toUtc.Offset != TimeSpan.Zero ||
            fromUtc > toUtc || toUtc - fromUtc > TimeSpan.FromDays(90) ||
            interval is not CandleQueryInterval.OneMinute and not CandleQueryInterval.FiveMinute)
            return BadRequest("Provide symbol, UTC fromUtc/toUtc (maximum 90 days), and interval 1 or 5.");
        var repository = services.GetService(typeof(IMarketCandleRepository)) as IMarketCandleRepository;
        if (repository is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        return Ok(await repository.GetAsync(symbol, (CandleInterval)interval, fromUtc, toUtc, cancellationToken));
    }

    [HttpGet("latest")]
    public async Task<IActionResult> Latest([FromQuery] string symbol, [FromQuery] CandleQueryInterval interval,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(symbol) || interval is not CandleQueryInterval.OneMinute and not CandleQueryInterval.FiveMinute)
            return BadRequest("Provide a symbol and interval 1 or 5.");
        var repository = services.GetService(typeof(IMarketCandleRepository)) as IMarketCandleRepository;
        if (repository is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        var candle = await repository.GetLatestAsync(symbol, (CandleInterval)interval, cancellationToken);
        return candle is null ? NotFound() : Ok(candle);
    }
}
