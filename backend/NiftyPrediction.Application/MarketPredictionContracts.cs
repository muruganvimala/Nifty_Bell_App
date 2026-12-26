namespace NiftyPrediction.Application;

public sealed record MarketPredictionRequest(string Symbol = "NIFTY", DateTimeOffset? AsOfUtc = null);

public sealed record PredictionCandleDto(DateTimeOffset TimestampUtc, decimal Open, decimal High,
    decimal Low, decimal Close, decimal? Volume, bool IsFinal, int DataQuality);

public sealed record PythonPredictionRequest(string Symbol, string ModelVersion,
    IReadOnlyList<PredictionCandleDto> Candles, DateTimeOffset? AsOfUtc = null);

public interface IMarketPredictionService
{
    Task<string> PredictLatestAsync(string symbol, CancellationToken cancellationToken, DateTimeOffset? asOfUtc = null, bool record = true, DateTimeOffset? expectedStart = null);
}
