namespace NiftyPrediction.Domain;

public sealed class MarketCollectionStatus
{
    public string Symbol { get; set; } = string.Empty;
    public CandleInterval Interval { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateOnly RequestedFromDate { get; set; }
    public DateOnly RequestedToDate { get; set; }
    public DateOnly? ProcessedFromDate { get; set; }
    public DateOnly? ProcessedToDate { get; set; }
    public int InsertedCandles { get; set; }
    public int SkippedDuplicates { get; set; }
    public int FailedRequests { get; set; }
    public DateTimeOffset? LastSuccessfulUpdateUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public string? Error { get; set; }
}
