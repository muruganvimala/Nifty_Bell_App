namespace NiftyPrediction.Domain;

public sealed class PredictionHistory
{
    public long Id { get; private set; }
    public required string Symbol { get; init; }
    public required string PredictionClass { get; init; }
    public required double DownProbability { get; init; }
    public required double SidewaysProbability { get; init; }
    public required double UpProbability { get; init; }
    public required DateTimeOffset InputCandleTimeUtc { get; init; }
    public required DateTimeOffset PredictionTimeUtc { get; init; }
    public required string ModelVersion { get; init; }
    public required string ModelHash { get; init; }
    public required string DataQuality { get; init; }
    public required string VolumeStatus { get; init; }
    public required long InferenceDurationMs { get; init; }
    public DateTimeOffset? AsOfUtc { get; init; }
}
