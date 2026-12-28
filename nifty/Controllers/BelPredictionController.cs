using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Infrastructure;
using NiftyPrediction.Application;

namespace NseMcpApi.Controllers;

[ApiController]
[Route("api/prediction/bel")]
public sealed class BelPredictionController : ControllerBase
{
    [HttpPost("early-warning/ml")]
    public async Task<IActionResult> MinuteModel(BelMinuteRequest request, [FromServices] IBelMinuteModel model,
        CancellationToken ct)
    {
        if (request.Symbol!="BEL" || request.Target is not ("A" or "B") || request.AsOfUtc==default)
            return BadRequest("BEL, asOfUtc and optional target A or B required.");
        try { return Ok(await model.PredictAsync(request,ct)); }
        catch (ArgumentException ex) { return UnprocessableEntity(new { error=ex.Message }); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return StatusCode(504,"Minute inference timeout."); }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or System.Text.Json.JsonException)
        { return StatusCode(503,"Experimental minute inference unavailable or incompatible."); }
    }

    [HttpGet("early-warning")]
    public async Task<IActionResult> EarlyWarning([FromQuery] DateTimeOffset asOfUtc,
        [FromServices] BelEarlyWarningService service, CancellationToken ct)
    {
        try { return Ok(await service.SessionAsync(asOfUtc,ct)); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("history")]
    public async Task<IActionResult> History(DateOnly tradingDate, [FromServices] MarketDataDbContext db,
        CancellationToken ct)
    {
        if (tradingDate.Year < 2000 || tradingDate > NseCalendar.Date(DateTimeOffset.UtcNow))
            return BadRequest("Invalid trading date.");
        var open = NseCalendar.Open(tradingDate);
        var end = NseCalendar.Close(tradingDate);
        var rows = await db.Predictions.AsNoTracking().Where(p => p.Symbol == "BEL" &&
            p.InputCandleTimeUtc >= open && p.InputCandleTimeUtc < end &&
            (p.ModelVersion.StartsWith("BEL-DIRECTION-") || p.ModelVersion.StartsWith("BEL-RISK-")))
            .OrderByDescending(p => p.InputCandleTimeUtc).ThenByDescending(p => p.PredictionTimeUtc)
            .ToListAsync(ct);
        return Ok(rows.GroupBy(x => x.InputCandleTimeUtc).Select(g =>
        {
            var direction = g.FirstOrDefault(x => x.ModelVersion.StartsWith("BEL-DIRECTION-"));
            var risk = g.FirstOrDefault(x => x.ModelVersion.StartsWith("BEL-RISK-"));
            return new {
                latestCandleUtc = g.Key, directionPrediction = direction?.PredictionClass,
                directionProbabilities = direction == null ? null : new Dictionary<string,double> {
                    ["UP"] = direction.UpProbability, ["DOWN"] = direction.DownProbability,
                    ["SIDEWAYS"] = direction.SidewaysProbability },
                suddenFallProbability = risk?.DownProbability
            };
        }));
    }

    [HttpGet("pressure")]
    public Task<IReadOnlyList<BelPressureDto>> PressureSeries(DateOnly tradingDate,
        [FromServices] BelPressureService service, CancellationToken ct) => service.SessionAsync(tradingDate,ct);

    [HttpPost("pressure")]
    public async Task<IActionResult> Pressure(BelRequest request, [FromServices] BelPressureService service,
        CancellationToken ct)
    {
        if (request.Symbol != "BEL" || request.AsOfUtc == default) return BadRequest("BEL and asOfUtc required.");
        try { return Ok(await service.AnalyzeAsync(request.AsOfUtc, ct)); }
        catch (ArgumentException ex) { return UnprocessableEntity(new { error = ex.Message }); }
    }

    [HttpPost("intraday")]
    public async Task<IActionResult> Predict(BelRequest request, [FromServices] IBelPredictionService service,
        CancellationToken ct)
    {
        if (request.Symbol != "BEL" || request.AsOfUtc == default) return BadRequest("BEL and asOfUtc required.");
        try { return Ok(await service.PredictAsync(request.AsOfUtc, ct)); }
        catch (ArgumentException ex) { return UnprocessableEntity(new { error = ex.Message }); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return StatusCode(504, "BEL inference timeout."); }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or System.Text.Json.JsonException)
        { return StatusCode(503, "BEL inference unavailable or incompatible."); }
    }
}
