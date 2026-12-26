namespace NiftyPrediction.Domain;

public sealed record MarketTick(string Symbol, DateTimeOffset TimestampUtc, decimal Price,
    decimal? IncrementalVolume, string EventId, long? SequenceNumber = null)
{
    public MarketTick Validate()
    {
        if (string.IsNullOrWhiteSpace(Symbol)) throw new ArgumentException("Symbol is required.");
        if (TimestampUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Tick timestamps must be UTC.");
        if (Price < 0) throw new ArgumentOutOfRangeException(nameof(Price));
        if (IncrementalVolume < 0) throw new ArgumentOutOfRangeException(nameof(IncrementalVolume));
        if (string.IsNullOrWhiteSpace(EventId)) throw new ArgumentException("EventId is required.");
        return this;
    }
}
