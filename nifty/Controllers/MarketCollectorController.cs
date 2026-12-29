using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Controllers;

public sealed record BackfillRequestDto(string Symbol, string Interval, DateOnly FromDate, DateOnly ToDate, bool MissingOnly = false, int MaximumExpectedRows = HistoricalCollectionPlanner.DefaultMaximumExpectedRows);
public sealed record CollectionPlanRequestDto(DateOnly FromDate, DateOnly ToDate, string[]? Symbols = null,
    string[]? Intervals = null, bool MissingOnly = false, int MaximumExpectedRows = HistoricalCollectionPlanner.DefaultMaximumExpectedRows);

[ApiController]
[Route("api/market/collector")]
public sealed class MarketCollectorController : ControllerBase
{
    [HttpPost("backfill")]
    public async Task<IActionResult> Backfill([FromBody] BackfillRequestDto request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Symbol) || request.FromDate > request.ToDate ||
            request.ToDate.DayNumber - request.FromDate.DayNumber > 1200)
            return BadRequest("Provide a supported symbol, a valid range, and no more than approximately three years of dates.");
        if (!TryParseInterval(request.Interval, out var interval))
            return BadRequest("Interval must be 1m/ONE_MINUTE or 5m/FIVE_MINUTE.");
        var normalizedSymbol = request.Symbol.Trim().ToUpperInvariant();
        if (normalizedSymbol is not ("NIFTY" or "BEL" or "BANKNIFTY" or "PSE"))
            return BadRequest("Supported symbols are BEL, NIFTY, BANKNIFTY and PSE.");

        var service = HttpContext.RequestServices.GetService(typeof(HistoricalCandleBackfillService)) as HistoricalCandleBackfillService;
        if (service is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        try
        {
            var result = await service.RunAsync(new BackfillRequest(request.Symbol, interval, request.FromDate, request.ToDate, request.MissingOnly, request.MaximumExpectedRows), cancellationToken);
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

    [HttpPost("plan")]
    public async Task<IActionResult> Plan([FromBody] CollectionPlanRequestDto request, CancellationToken cancellationToken)
    {
        try
        {
            var symbols = request.Symbols is { Length: > 0 } ? request.Symbols : null;
            var intervals = request.Intervals is { Length: > 0 }
                ? request.Intervals.Select(ParseInterval).ToArray()
                : null;
            var planRequest = new HistoricalCollectionPlanRequest(request.FromDate, request.ToDate, symbols, intervals, request.MissingOnly, request.MaximumExpectedRows);
            var plan = HistoricalCollectionPlanner.Create(planRequest);
            if (request.MissingOnly)
            {
                var repository = HttpContext.RequestServices.GetService(typeof(IMarketCandleRepository)) as IMarketCandleRepository;
                if (repository is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
                var selected = new List<HistoricalChunkPlan>();
                foreach (var chunk in plan.Chunks.Where(x => x.UnverifiedDates.Count == 0))
                {
                    var expected = HistoricalCandleBackfillService.ExpectedStarts(chunk.Symbol, chunk.Interval, chunk.FromDate, chunk.ToDate);
                    if (expected.Count == 0) continue;
                    var existing = await repository.GetAsync(chunk.Symbol, chunk.Interval, expected[0], expected[^1], cancellationToken);
                    var present = HistoricalCandleQualityValidator.Validate(chunk.Symbol, chunk.Interval, chunk.FromDate, chunk.ToDate, existing).Accepted.Select(x => x.StartUtc).ToHashSet();
                    var missing = expected.Count(x => !present.Contains(x));
                    if (missing > 0) selected.Add(chunk with { ExpectedSlots = missing });
                }
                plan = plan with { Chunks = selected, ExpectedSlots = selected.Sum(x => x.ExpectedSlots) };
            }
            return Ok(new { plan.ConfigurationIdentity, plan.ExpectedSlots, plan.UnverifiedDateCount,
                PlannedChunks = plan.Chunks.Count, MissingOnly = request.MissingOnly, plan.Chunks });
        }
        catch (ArgumentException exception) { return BadRequest(exception.Message); }
    }

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var store = HttpContext.RequestServices.GetService(typeof(IMarketCollectionStatusStore)) as IMarketCollectionStatusStore;
        if (store is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        var backfill = await store.GetAsync(cancellationToken);
        var checkpoints = HttpContext.RequestServices.GetService(typeof(IHistoricalCheckpointStore)) as IHistoricalCheckpointStore;
        var checkpoint = checkpoints is null ? null : await checkpoints.GetLatestAsync(cancellationToken);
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
            PlannedChunks = checkpoint?.Chunks.Count ?? backfill?.PlannedChunks ?? 0,
            CompletedChunks = checkpoint?.Chunks.Count(x => x.State == HistoricalChunkState.Completed) ?? backfill?.CompletedChunks ?? 0,
            DownloadedRows = checkpoint?.Chunks.Sum(x => x.DownloadedRows) ?? backfill?.DownloadedRows ?? 0,
            PercentageComplete = checkpoint is null ? backfill?.PercentageComplete ?? 0 : HistoricalCollectionPlanner.CompletionPercent(checkpoint),
            RecoveryStatus = checkpoint?.State.ToString() ?? backfill?.Status,
            CollectionConfigurationIdentity = checkpoint?.ConfigurationIdentity,
            StartedAtUtc = checkpoint?.CreatedAtUtc ?? backfill?.StartedAtUtc,
            ElapsedMilliseconds = checkpoint is null ? backfill?.ElapsedMilliseconds ?? 0 :
                (long)Math.Max(0, ((checkpoint.State == HistoricalCollectionState.Running ? DateTimeOffset.UtcNow : checkpoint.UpdatedAtUtc)
                    - checkpoint.CreatedAtUtc).TotalMilliseconds),
            ExpectedSessionSlots = checkpoint?.Chunks.Sum(x => x.ExpectedSlots) ?? 0,
            CompletedSessionSlots = checkpoint?.Chunks.Where(x => x.State == HistoricalChunkState.Completed).Sum(x => x.ExpectedSlots) ?? 0,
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

    [HttpGet("checkpoints/latest")]
    public async Task<IActionResult> LatestCheckpoint(CancellationToken cancellationToken)
    {
        var store = HttpContext.RequestServices.GetService(typeof(IHistoricalCheckpointStore)) as IHistoricalCheckpointStore;
        if (store is null) return Problem("Market database is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        var checkpoint = await store.GetLatestAsync(cancellationToken);
        return checkpoint is null ? NoContent() : Ok(checkpoint);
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

    private static CandleInterval ParseInterval(string value) => TryParseInterval(value, out var result)
        ? result : throw new ArgumentException($"Unsupported interval '{value}'.");
}
