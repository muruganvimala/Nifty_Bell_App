using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Controllers;

[ApiController]
[Route("api/prediction/nifty")]
public sealed class PredictionHistoryController(IServiceProvider services, TimeProvider clock,
    SessionCoverageMonitor coverage, PredictionEvaluation evaluation) : ControllerBase
{
    private IPredictionHistoryStore? History => services.GetService<IPredictionHistoryStore>();
    private IMarketCandleRepository? Candles => services.GetService<IMarketCandleRepository>();

    [HttpGet("history")]
    public async Task<IActionResult> List(CancellationToken token, int limit = 100, DateTimeOffset? beforeUtc = null)
    {
        if (limit is < 1 or > 1000) return BadRequest("limit must be 1 through 1000.");
        if (History is not { } history) return Problem("Market database is not configured.", statusCode: 503);
        return Ok(await history.ReadAsync(limit, beforeUtc?.ToUniversalTime(), token));
    }

    [HttpGet("history/latest")]
    public async Task<IActionResult> Latest(CancellationToken token)
    {
        if (History is not { } history) return Problem("Market database is not configured.", statusCode: 503);
        var latest = (await history.ReadAsync(1, null, token)).FirstOrDefault();
        return latest == null ? NoContent() : Ok(latest);
    }

    [HttpGet("accuracy")]
    public async Task<IActionResult> Accuracy(CancellationToken token, int limit = 500, DateTimeOffset? beforeUtc = null)
    {
        if (limit is < 1 or > 1000) return BadRequest("limit must be 1 through 1000.");
        if (History is not { } history || Candles is not { } repository)
            return Problem("Market database is not configured.", statusCode: 503);
        var rows = await history.ReadAsync(limit, beforeUtc?.ToUniversalTime(), token);
        var candles = new List<MarketCandle>();
        foreach (var day in rows.GroupBy(p => NseCalendar.Date(p.InputCandleTimeUtc)))
            candles.AddRange(await repository.GetAsync("NIFTY", CandleInterval.FiveMinutes,
                day.Min(p => p.InputCandleTimeUtc), day.Max(p => p.InputCandleTimeUtc).AddMinutes(30), token));
        return Ok(new { predictions = rows.Count, sidewaysThreshold = PredictionEvaluation.SidewaysThreshold,
            horizons = evaluation.Score(rows, candles, clock.GetUtcNow()) });
    }

    [HttpGet("coverage")]
    public async Task<IActionResult> Coverage(CancellationToken token, DateOnly? tradingDate = null)
    {
        if (Candles is not { } repository) return Problem("Market database is not configured.", statusCode: 503);
        var now = clock.GetUtcNow();
        var day = tradingDate ?? NseCalendar.Date(now);
        if (day > NseCalendar.Date(now) || day.Year < 1900) return BadRequest("Invalid trading date.");
        var open = NseCalendar.Open(day);
        var bars = await repository.GetAsync("NIFTY", CandleInterval.FiveMinutes, open, NseCalendar.Close(NseCalendar.Date(open),"NIFTY").AddMinutes(-5), token);
        return Ok(coverage.Check(day, bars, now));
    }
}
