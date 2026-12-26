using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;

namespace NseMcpApi.Controllers;

[ApiController]
[Route("api/prediction/nifty")]
public sealed class MarketPredictionController(IServiceProvider services) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Predict([FromBody] MarketPredictionRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Symbol)) return BadRequest("symbol is required.");
        var predictionService = services.GetService(typeof(IMarketPredictionService)) as IMarketPredictionService;
        if (predictionService is null)
            return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        try
        {
            var result = await predictionService.PredictLatestAsync(request.Symbol, cancellationToken, request.AsOfUtc);
            return Content(result, "application/json");
        }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable); }
        catch (HttpRequestException ex) { return Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway); }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return Problem("Python inference service timed out.", statusCode: StatusCodes.Status504GatewayTimeout); }
    }

    [HttpGet("latest")]
    public async Task<IActionResult> Latest(CancellationToken cancellationToken)
    {
        var predictionService = services.GetService(typeof(IMarketPredictionService)) as IMarketPredictionService;
        if (predictionService is null)
            return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        try
        {
            var result = await predictionService.PredictLatestAsync("NIFTY", cancellationToken, record: false);
            return Content(result, "application/json");
        }
        catch (InvalidOperationException ex) { return Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable); }
        catch (HttpRequestException ex) { return Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway); }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return Problem("Python inference service timed out.", statusCode: StatusCodes.Status504GatewayTimeout); }
    }
}
