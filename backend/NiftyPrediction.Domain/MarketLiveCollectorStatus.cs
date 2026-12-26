namespace NiftyPrediction.Domain;

public sealed class MarketLiveCollectorStatus
{
    public string Symbol { get; set; } = "NIFTY";
    public string ConnectionState { get; set; } = "Stopped";
    public DateTimeOffset? LastSuccessfulTickUtc { get; set; }
    public DateTimeOffset? LastFinalizedOneMinuteUtc { get; set; }
    public DateTimeOffset? LastFinalizedFiveMinuteUtc { get; set; }
    public int ReconnectionCount { get; set; }
    public int ProcessingErrors { get; set; }
    public bool MissingDataDetected { get; set; }
    public DateTimeOffset? LastGapUtc { get; set; }
    public string? Detail { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
