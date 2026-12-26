namespace NiftyPrediction.Application;

public sealed record BelMinuteRequest(string Symbol, DateTimeOffset AsOfUtc, string Target = "A");

public sealed record BelMinuteResult(string Symbol, string ModelVersion, string Target, bool Experimental,
    string Prediction, double SuddenFallProbability, int HorizonMinutes, DateTimeOffset LatestCandleTimestampUtc,
    string DataQuality, string ModelHash, int RuleScore, double? SelectedThreshold, DateOnly TrainedThrough);

public interface IBelMinuteModel
{
    Task<BelMinuteResult> PredictAsync(BelMinuteRequest request, CancellationToken ct);
}
