using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Controllers;

public sealed record BackfillRequestDto(string Symbol, string Interval, DateOnly FromDate, DateOnly ToDate);

[ApiController]
[Route("api/market/collector")]
public sealed class MarketCollectorController : ControllerBase
{
    [HttpPost("backfill")]
    public async Task<IActionResult> Backfill([FromBody] BackfillRequestDto request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Symbol) || request.FromDate > request.ToDate ||
            request.ToDate.DayNumber - request.FromDate.DayNumber > 800)
            return BadRequest("Provide symbol NIFTY, a valid date range, and no more than approximately two years of dates.");
        if (!TryParseInterval(request.Interval, out var interval))
            return BadRequest("Interval must be 1m/ONE_MINUTE or 5m/FIVE_MINUTE.");
        if (!string.Equals(request.Symbol, "NIFTY", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Only NIFTY 50 is supported.");

        var service = HttpContext.RequestServices.GetService(typeof(HistoricalCandleBackfillService)) as HistoricalCandleBackfillService;
        if (service is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        try
        {
            var result = await service.RunAsync(new BackfillRequest(request.Symbol, interval, request.FromDate, request.ToDate), cancellationToken);
            return Ok(result);
        }
        catch (SmartApiException exception)
        {
            var statusCode = exception.IsTransient ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status502BadGateway;
            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = "SmartAPI historical backfill failed",
                Detail = exception.Message
            };
            problem.Extensions["code"] = exception.Code;
            if (exception.ProviderErrorCode is not null) problem.Extensions["providerErrorCode"] = exception.ProviderErrorCode;
            if (exception.RequestPath is not null) problem.Extensions["requestEndpointPath"] = exception.RequestPath;
            if (exception.SanitizedRequestBody is not null) problem.Extensions["sanitizedRequestBody"] = exception.SanitizedRequestBody;
            return StatusCode(statusCode, problem);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var store = HttpContext.RequestServices.GetService(typeof(IMarketCollectionStatusStore)) as IMarketCollectionStatusStore;
        if (store is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        var backfill = await store.GetAsync(cancellationToken);
        var liveStore = HttpContext.RequestServices.GetService(typeof(ILiveCollectorStatusStore)) as ILiveCollectorStatusStore;
        var live = liveStore is null ? null : await liveStore.GetLiveAsync(cancellationToken);
        if (backfill is null && live is null) return NoContent();
        return Ok(new
        {
            Status = live?.ConnectionState ?? backfill?.Status ?? "Stopped",
            Symbol = live?.Symbol ?? backfill?.Symbol ?? "NIFTY",
            Interval = backfill?.Interval,
            RequestedStartDate = backfill?.RequestedFromDate,
            RequestedEndDate = backfill?.RequestedToDate,
            ProcessedStartDate = backfill?.ProcessedFromDate,
            ProcessedEndDate = backfill?.ProcessedToDate,
            backfill?.InsertedCandles,
            backfill?.SkippedDuplicates,
            FailedRequests = backfill?.FailedRequests ?? 0,
            backfill?.LastSuccessfulUpdateUtc,
            WebSocketConnectionState = live?.ConnectionState ?? "Stopped",
            live?.LastSuccessfulTickUtc,
            live?.LastFinalizedOneMinuteUtc,
            live?.LastFinalizedFiveMinuteUtc,
            ReconnectionCount = live?.ReconnectionCount ?? 0,
            ProcessingErrors = live?.ProcessingErrors ?? 0,
            MissingDataDetected = live?.MissingDataDetected ?? false,
            live?.LastGapUtc,
            Detail = live?.Detail ?? backfill?.Error
        });
    }

    private static bool TryParseInterval(string value, out CandleInterval interval)
    {
        switch (value.Trim().ToUpperInvariant())
        {
            case "1M":
            case "ONE_MINUTE":
            case "ONEMINUTE": interval = CandleInterval.OneMinute; return true;
            case "5M":
            case "FIVE_MINUTE":
            case "FIVEMINUTES": interval = CandleInterval.FiveMinutes; return true;
            default: interval = default; return false;
        }
    }
}
