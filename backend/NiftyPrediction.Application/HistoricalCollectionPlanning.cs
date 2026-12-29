using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public enum HistoricalChunkState { Pending, Running, Completed, Failed, Cancelled, BlockedUnverifiedCalendar }
public enum HistoricalCollectionState { Pending, Running, Completed, Failed, Cancelled }

public sealed record HistoricalCollectionPlanRequest(DateOnly FromDate, DateOnly ToDate,
    IReadOnlyList<string>? Symbols = null, IReadOnlyList<CandleInterval>? Intervals = null,
    bool MissingOnly = false, int MaximumExpectedRows = HistoricalCollectionPlanner.DefaultMaximumExpectedRows,
    bool DeferObservedIndexTail = false);

public sealed record HistoricalChunkPlan(int Index, string Symbol, CandleInterval Interval,
    DateOnly FromDate, DateOnly ToDate, int ExpectedSlots, IReadOnlyList<DateOnly> UnverifiedDates,
    string ConfigurationIdentity, string ChunkKey);

public sealed record HistoricalCollectionPlan(IReadOnlyList<HistoricalChunkPlan> Chunks,
    int ExpectedSlots, int UnverifiedDateCount, string ConfigurationIdentity);

public sealed record HistoricalChunkCheckpoint(string ChunkKey, string Symbol, CandleInterval Interval,
    DateOnly FromDate, DateOnly ToDate, int ExpectedSlots, HistoricalChunkState State, int DownloadedRows,
    int InsertedRows, int DuplicateRows, int FailedRequests, string? Diagnostic,
    DateTimeOffset UpdatedAtUtc);

public sealed record HistoricalCollectionCheckpoint(string CollectionKey, string ConfigurationIdentity,
    string Symbol, CandleInterval Interval, DateOnly FromDate, DateOnly ToDate,
    HistoricalCollectionState State, IReadOnlyList<HistoricalChunkCheckpoint> Chunks,
    DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

public interface IHistoricalCheckpointStore
{
    Task<HistoricalCollectionCheckpoint?> GetAsync(string collectionKey, CancellationToken cancellationToken);
    Task<HistoricalCollectionCheckpoint?> GetLatestAsync(CancellationToken cancellationToken);
    Task SaveAsync(HistoricalCollectionCheckpoint checkpoint, CancellationToken cancellationToken);
}

public sealed record HistoricalRawResponse(string Provider, string EndpointPath, string Symbol,
    string Exchange, string InstrumentToken, CandleInterval Interval, DateTimeOffset RequestedFrom,
    DateTimeOffset RequestedTo, DateTimeOffset ReceivedAtUtc, string RawJson);

public interface IHistoricalRawResponseArchive
{
    Task ArchiveAsync(HistoricalRawResponse response, CancellationToken cancellationToken);
}


public static class HistoricalCollectionPlanner
{
    public const int DefaultMaximumExpectedRows = 6000;
    public const int ObservedResponseCeiling = 8000;
    public const string CalendarIdentity = "NSE-effective-sessions-20261229-v3";
    public const string ContractIdentity = "SmartAPI-historical-raw-v1";

    public static HistoricalCollectionPlan Create(HistoricalCollectionPlanRequest request)
    {
        if (request.MaximumExpectedRows is < 375 or > DefaultMaximumExpectedRows)
            throw new ArgumentOutOfRangeException(nameof(request.MaximumExpectedRows), "Expected row cap must be between 375 and 6000.");
        if (request.ToDate < request.FromDate) throw new ArgumentException("toDate must not precede fromDate.");
        var pairs = request.Symbols is null && request.Intervals is null
            ? new[] { ("BEL", CandleInterval.OneMinute), ("BEL", CandleInterval.FiveMinutes),
                ("NIFTY", CandleInterval.FiveMinutes), ("BANKNIFTY", CandleInterval.FiveMinutes), ("PSE", CandleInterval.FiveMinutes) }
            : (request.Symbols ?? ["BEL", "NIFTY", "BANKNIFTY", "PSE"])
                .SelectMany(symbol => (request.Intervals ?? (symbol.Trim().Equals("BEL", StringComparison.OrdinalIgnoreCase)
                    ? [CandleInterval.OneMinute, CandleInterval.FiveMinutes] : [CandleInterval.FiveMinutes])).Select(interval => (symbol, interval))).ToArray();
        if (pairs.Length == 0) throw new ArgumentException("At least one symbol and interval are required.");
        if (pairs.Any(x => x.Item2 is not (CandleInterval.OneMinute or CandleInterval.FiveMinutes)))
            throw new ArgumentException("Only one-minute and five-minute intervals are supported.");
        var normalizedPairs = pairs.Select(x => (Symbol: x.Item1.Trim().ToUpperInvariant(), Interval: x.Item2)).Distinct().ToArray();
        if (normalizedPairs.Any(x => x.Symbol is not ("BEL" or "NIFTY" or "BANKNIFTY" or "PSE")))
            throw new ArgumentException("Supported collection symbols are BEL, NIFTY, BANKNIFTY and PSE.");

        var identity = ContractIdentity + "|" + CalendarIdentity + $"|rows={request.MaximumExpectedRows}|deferIndexTail={request.DeferObservedIndexTail}";
        var chunks = new List<HistoricalChunkPlan>();
        foreach (var pair in normalizedPairs.OrderBy(x => x.Symbol, StringComparer.Ordinal).ThenBy(x => (int)x.Interval))
        {
            var symbol = pair.Symbol;
            var interval = pair.Interval;
            var maxDays = interval == CandleInterval.OneMinute ? 30 : 100;
            var cursor = request.FromDate;
            while (cursor <= request.ToDate)
            {
                var end = cursor;
                var known = NseCalendar.Known(cursor);
                var slots = NseCalendar.Minutes(cursor, symbol) / (int)interval;
                while (end < request.ToDate && end.DayNumber - cursor.DayNumber + 1 < maxDays && NseCalendar.Known(end.AddDays(1)) == known
                    && !IsSpecial(cursor) && !IsSpecial(end.AddDays(1))
                    && slots + NseCalendar.Minutes(end.AddDays(1), symbol) / (int)interval <= request.MaximumExpectedRows)
                {
                    end = end.AddDays(1);
                    slots += NseCalendar.Minutes(end, symbol) / (int)interval;
                }
                var unverified = known ? Array.Empty<DateOnly>() : Enumerable.Range(0, end.DayNumber - cursor.DayNumber + 1)
                    .Select(i => cursor.AddDays(i)).ToArray();
                var expected = 0;
                for (var day = cursor; day <= end; day = day.AddDays(1))
                    if (NseCalendar.Known(day) && NseCalendar.Kind(day) != "closed" && NseCalendar.Minutes(day, symbol) > 0)
                        expected += NseCalendar.Minutes(day, symbol) / (int)interval;
                var stable = $"{identity}|{symbol}|{(int)interval}|{cursor:yyyy-MM-dd}|{end:yyyy-MM-dd}";
                var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stable))).ToLowerInvariant();
                chunks.Add(new HistoricalChunkPlan(chunks.Count, symbol, interval, cursor, end,
                    expected, unverified, identity, key));
                cursor = end.AddDays(1);
            }
        }
        return new HistoricalCollectionPlan(chunks, chunks.Sum(x => x.ExpectedSlots),
            chunks.Sum(x => x.UnverifiedDates.Count), identity);
    }

    private static bool IsSpecial(DateOnly day) => NseCalendar.Kind(day) is "split24" or "diwali24" or "diwali25" or "muhurat" or "budget";

    public static string CollectionKey(HistoricalCollectionPlanRequest request, string identity)
    {
        var plan = Create(request);
        var symbolKey = string.Join(',', plan.Chunks.Select(x => x.Symbol).Distinct().Order(StringComparer.Ordinal));
        var intervalKey = string.Join(',', plan.Chunks.Select(x => (int)x.Interval).Distinct().Order().Select(x => x.ToString()));
        var value = $"{identity}|{request.FromDate:yyyy-MM-dd}|{request.ToDate:yyyy-MM-dd}|{symbolKey}|{intervalKey}|missing={request.MissingOnly}";
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    public static double CompletionPercent(HistoricalCollectionCheckpoint checkpoint)
    {
        var expected = checkpoint.Chunks.Sum(x => x.ExpectedSlots);
        if (expected == 0) return checkpoint.Chunks.All(x => x.State == HistoricalChunkState.Completed) ? 100 : 0;
        var completed = checkpoint.Chunks.Where(x => x.State == HistoricalChunkState.Completed).Sum(x => x.ExpectedSlots);
        return 100d * completed / expected;
    }
}
