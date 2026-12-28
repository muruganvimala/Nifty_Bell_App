using NiftyPrediction.Domain;
using System.Collections.Concurrent;

namespace NiftyPrediction.Application;

public sealed record ResolvedInstrument(string Symbol, string Exchange, string Token);

public interface IInstrumentResolver
{
    Task<ResolvedInstrument> ResolveAsync(string symbol, CancellationToken cancellationToken);
}

public interface IHistoricalCandleSource
{
    Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
        DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken);
}

public sealed record BackfillRequest(string Symbol, CandleInterval Interval, DateOnly FromDate, DateOnly ToDate);

public sealed class HistoricalCandleBackfillService(
    IInstrumentResolver instruments,
    IHistoricalCandleSource source,
    IMarketCandleRepository candles,
    IMarketCollectionStatusStore statuses)
{
    private static readonly TimeZoneInfo IndiaTimeZone = ResolveIndiaTimeZone();
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> JobLocks = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<(DateOnly From, DateOnly To)> CreateChunks(
        DateOnly fromDate, DateOnly toDate, CandleInterval interval)
    {
        ValidateInterval(interval);
        if (toDate < fromDate) throw new ArgumentException("toDate must be on or after fromDate.");
        var maximumDays = interval == CandleInterval.OneMinute ? 30 : 100;
        var chunks = new List<(DateOnly, DateOnly)>();
        var cursor = fromDate;
        while (cursor <= toDate)
        {
            var end = cursor.AddDays(maximumDays - 1);
            if (end > toDate) end = toDate;
            chunks.Add((cursor, end));
            cursor = end.AddDays(1);
        }
        return chunks;
    }

    public static void ValidateInterval(CandleInterval interval)
    {
        if (interval is not CandleInterval.OneMinute and not CandleInterval.FiveMinutes)
            throw new ArgumentOutOfRangeException(nameof(interval), "Only 1-minute and 5-minute candles are supported.");
    }

    public async Task<BackfillStatusDto> RunAsync(BackfillRequest request, CancellationToken cancellationToken)
    {
        var symbol = request.Symbol.Trim().ToUpperInvariant();
        if (symbol != "NIFTY") throw new ArgumentException("Only the NIFTY 50 index is currently supported.");
        ValidateInterval(request.Interval);
        if(!NseCalendar.VerifiedRange(request.FromDate,request.ToDate))
            throw new ArgumentException("Unverified NSE schedule.");
        var jobLock = JobLocks.GetOrAdd($"{symbol}:{request.Interval}", _ => new SemaphoreSlim(1, 1));
        await jobLock.WaitAsync(cancellationToken);
        try
        {
        var chunks = CreateChunks(request.FromDate, request.ToDate, request.Interval);
        var previous = await statuses.GetAsync(cancellationToken);
        var sameRequest = previous is not null && previous.Symbol == symbol && previous.Interval == request.Interval &&
            previous.RequestedFromDate == request.FromDate && previous.RequestedToDate == request.ToDate;
        var resume = sameRequest && previous!.Status is "Failed" or "Cancelled";
        var status = new BackfillStatusDto("Running", symbol, request.Interval, request.FromDate,
            request.ToDate, sameRequest ? previous!.ProcessedFromDate : null,
            sameRequest ? previous!.ProcessedToDate : null,
            resume ? previous!.InsertedCandles : 0, resume ? previous!.SkippedDuplicates : 0,
            resume ? previous!.FailedRequests : 0, resume ? previous!.LastSuccessfulUpdateUtc : null);
        await statuses.SetAsync(status, cancellationToken);

        try
        {
            var instrument = await instruments.ResolveAsync(symbol, cancellationToken);
            foreach (var chunk in chunks)
            {
                if (resume && status.ProcessedToDate.HasValue && chunk.To <= status.ProcessedToDate.Value)
                    continue;
                cancellationToken.ThrowIfCancellationRequested();
                var (fromLocal, toLocal) = ToProviderRange(chunk.From, chunk.To);
                var batch = await source.GetAsync(instrument, request.Interval, fromLocal, toLocal, cancellationToken);
                var ordered = batch.OrderBy(x => x.StartUtc).ToArray();
                var persistence = await candles.UpsertAsync(ordered, cancellationToken);
                var lastSuccessful = ordered.Length > 0 ? ordered[^1].StartUtc : status.LastSuccessfulUpdateUtc;
                status = status with
                {
                    ProcessedFromDate = status.ProcessedFromDate ?? chunk.From,
                    ProcessedToDate = chunk.To,
                    InsertedCandles = status.InsertedCandles + persistence.Inserted,
                    SkippedDuplicates = status.SkippedDuplicates + persistence.SkippedDuplicates,
                    LastSuccessfulUpdateUtc = lastSuccessful
                };
                await statuses.SetAsync(status, cancellationToken);
            }

            status = status with { Status = "Completed" };
            await statuses.SetAsync(status, cancellationToken);
            return status;
        }
        catch (OperationCanceledException)
        {
            status = status with { Status = "Cancelled", Error = "Backfill was cancelled." };
            await statuses.SetAsync(status, CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            status = status with
            {
                Status = "Failed",
                FailedRequests = status.FailedRequests + 1,
                Error = $"Backfill stopped after a failed chunk ({exception.GetType().Name}). Re-submit the same date range to resume safely; stored candles are idempotent."
            };
            await statuses.SetAsync(status, CancellationToken.None);
            throw;
        }
        }
        finally { jobLock.Release(); }
    }

    private static (DateTimeOffset From, DateTimeOffset To) ToProviderRange(DateOnly from, DateOnly to)
    {
        var fromLocal=TimeZoneInfo.ConvertTime(NseCalendar.Open(from),IndiaTimeZone);
        var toLocal=TimeZoneInfo.ConvertTime(NseCalendar.Close(to,"NIFTY"),IndiaTimeZone);
        return (fromLocal, toLocal);
    }

    private static TimeZoneInfo ResolveIndiaTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
    }
}
