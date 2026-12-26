namespace NiftyPrediction.Domain;

public enum CandleInterval
{
    OneMinute = 1,
    FiveMinutes = 5
}

public enum CandleDataQuality
{
    Unknown = 0,
    Sparse = 1,
    Observed = 2,
    Complete = 3,
    HistoricalValidated = 4
}

public sealed record MarketCandle
{
    public long Id { get; private set; }
    public string Symbol { get; private set; } = string.Empty;
    public CandleInterval Interval { get; private set; }
    public DateTimeOffset StartUtc { get; private set; }
    public decimal Open { get; private set; }
    public decimal High { get; private set; }
    public decimal Low { get; private set; }
    public decimal Close { get; private set; }
    public decimal? Volume { get; private set; }
    public bool IsFinal { get; private set; }
    public CandleDataQuality DataQuality { get; private set; }
    public int ObservedTickCount { get; private set; }
    public DateTimeOffset EndTimeUtc => StartUtc.AddMinutes((int)Interval);

    private MarketCandle() { }

    public MarketCandle(string symbol, CandleInterval interval, DateTimeOffset startUtc,
        decimal open, decimal high, decimal low, decimal close, decimal? volume, bool isFinal = true,
        CandleDataQuality dataQuality = CandleDataQuality.Unknown, int observedTickCount = 0)
    {
        if (string.IsNullOrWhiteSpace(symbol)) throw new ArgumentException("Symbol is required.", nameof(symbol));
        if (startUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Candle timestamps must be UTC.", nameof(startUtc));
        if (interval is not CandleInterval.OneMinute and not CandleInterval.FiveMinutes) throw new ArgumentOutOfRangeException(nameof(interval));
        var boundary = (int)interval * 60;
        if (startUtc.ToUnixTimeSeconds() % boundary != 0) throw new ArgumentException("Timestamp must align to the candle interval.", nameof(startUtc));
        if (low > high || open < low || open > high || close < low || close > high)
            throw new ArgumentException("OHLC values are inconsistent.");
        if (volume < 0) throw new ArgumentOutOfRangeException(nameof(volume));
        if (observedTickCount < 0) throw new ArgumentOutOfRangeException(nameof(observedTickCount));

        Symbol = symbol.Trim().ToUpperInvariant();
        Interval = interval;
        StartUtc = startUtc;
        Open = open;
        High = high;
        Low = low;
        Close = close;
        Volume = volume;
        IsFinal = isFinal;
        DataQuality = dataQuality;
        ObservedTickCount = observedTickCount;
    }

    public void FinalizeCandle() => IsFinal = true;
}
