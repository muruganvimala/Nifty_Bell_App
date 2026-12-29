using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public interface IMarketCandleRepository
{
    Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol, CandleInterval interval,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
    Task<MarketCandle?> GetLatestAsync(string symbol, CandleInterval interval, CancellationToken cancellationToken);
    Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> candles, CancellationToken cancellationToken);
}

public sealed record CandleUpsertResult(int Inserted, int SkippedDuplicates);

public interface IMarketCollectionStatusStore
{
    Task<BackfillStatusDto?> GetAsync(CancellationToken cancellationToken);
    Task SetAsync(BackfillStatusDto status, CancellationToken cancellationToken);
}

public sealed record BackfillStatusDto(string Status, string Symbol, CandleInterval Interval,
    DateOnly RequestedFromDate, DateOnly RequestedToDate, DateOnly? ProcessedFromDate,
    DateOnly? ProcessedToDate, int InsertedCandles, int SkippedDuplicates,
    int FailedRequests, DateTimeOffset? LastSuccessfulUpdateUtc, string? Error = null,
    int PlannedChunks = 0, int CompletedChunks = 0, int DownloadedRows = 0,
    double PercentageComplete = 0, DateTimeOffset? StartedAtUtc = null,
    long ElapsedMilliseconds = 0);

public sealed record LiveCollectorStatusDto(string ConnectionState, string Symbol,
    DateTimeOffset? LastSuccessfulTickUtc, DateTimeOffset? LastFinalizedOneMinuteUtc,
    DateTimeOffset? LastFinalizedFiveMinuteUtc, int ReconnectionCount, int ProcessingErrors,
    bool MissingDataDetected, DateTimeOffset? LastGapUtc, string? Detail);

public interface ILiveCollectorStatusStore
{
    Task<LiveCollectorStatusDto?> GetLiveAsync(CancellationToken cancellationToken);
    Task SetLiveAsync(LiveCollectorStatusDto status, CancellationToken cancellationToken);
}

public interface IMarketRealtimePublisher
{
    Task PublishCandleAsync(MarketCandle candle, CancellationToken cancellationToken);
    Task PublishStatusAsync(LiveCollectorStatusDto status, CancellationToken cancellationToken);
}
