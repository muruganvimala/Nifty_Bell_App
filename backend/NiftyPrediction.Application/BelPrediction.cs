namespace NiftyPrediction.Application;

public record BelRequest(string Symbol, DateTimeOffset AsOfUtc);

public record BelPrediction(string Symbol, bool Experimental, string DirectionPrediction,
    Dictionary<string,double> DirectionProbabilities, string SuddenFallPrediction, double SuddenFallProbability,
    string BaselineSignal, string[] TriggeredConditions, double Confidence, decimal Support, decimal Resistance,
    DateTimeOffset LatestCandleUtc, string DirectionModelVersion, string DirectionModelHash,
    string RiskModelVersion, string RiskModelHash, string DataQuality, string VolumeStatus,
    long InferenceLatencyMs, string? SectorIndex, Dictionary<string,double?> Indicators);

public record BelCompleted(string Symbol, string ModelType, string ModelVersion, BelPrediction Result);

public interface IBelPublisher
{
    Task PublishAsync(BelCompleted completed, CancellationToken ct);
}

public interface IBelPressurePublisher
{
    Task PublishPressureAsync(BelPressureDto pressure, CancellationToken ct);
}

public interface IBelPredictionService
{
    Task<BelPrediction> PredictAsync(DateTimeOffset cutoff, CancellationToken ct);
}
