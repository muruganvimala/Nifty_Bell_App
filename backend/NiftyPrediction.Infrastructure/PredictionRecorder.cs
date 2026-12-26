using System.Text.Json;
using Microsoft.Extensions.Logging;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class PredictionRecorder(IPredictionHistoryStore history, IPredictionPublisher publisher,
    ILogger<PredictionRecorder> logger)
{
    public async Task RecordAsync(string body, DateTimeOffset input, DateTimeOffset predicted,
        DateTimeOffset? asOf, long latency, CancellationToken token)
    {
        // PythonMarketPredictionService has checked V1, class, hash and normalized probabilities.
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if (root.GetProperty("status").GetString() != "available") return;
        string Required(string key, int maxLength)
        {
            if (!root.TryGetProperty(key, out var property) || property.ValueKind != JsonValueKind.String ||
                property.GetString() is not { } value || string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
                throw new HttpRequestException("Incomplete V1 prediction metadata.");
            return value;
        }
        if (Required("symbol", 32) != "NIFTY" || !root.GetProperty("timestampUtc").TryGetDateTimeOffset(out var stamp)
            || stamp != input)
            throw new HttpRequestException("Python prediction does not match the input candle.");
        var probabilities = root.GetProperty("probabilities");
        var row = new PredictionHistory
        {
            Symbol = "NIFTY", PredictionClass = Required("prediction", 8),
            DownProbability = probabilities.GetProperty("DOWN").GetDouble(),
            SidewaysProbability = probabilities.GetProperty("SIDEWAYS").GetDouble(),
            UpProbability = probabilities.GetProperty("UP").GetDouble(),
            InputCandleTimeUtc = input, PredictionTimeUtc = predicted, AsOfUtc = asOf,
            ModelVersion = Required("modelVersion", 32), ModelHash = Required("modelHash", 64),
            DataQuality = Required("dataQuality", 128), VolumeStatus = Required("volumeStatus", 32),
            InferenceDurationMs = latency
        };
        if (!await history.TryInsertAsync(row, token)) return;
        try { await publisher.PublishAsync(row, token); }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            logger.LogWarning("Prediction {Id} saved but SignalR delivery failed ({Type})", row.Id, ex.GetType().Name);
        }
    }
}
