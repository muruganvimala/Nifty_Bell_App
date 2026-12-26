using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public static class CandleAggregation
{
    // Only complete, contiguous, exchange-aligned 1-minute windows are rolled up.
    public static MarketCandle? ToFiveMinute(IReadOnlyCollection<MarketCandle> minuteCandles)
    {
        if (minuteCandles.Count != 5) return null;
        var ordered = minuteCandles.OrderBy(x => x.StartUtc).ToArray();
        if (ordered.Any(x => x.Interval != CandleInterval.OneMinute || x.Symbol != ordered[0].Symbol)) return null;
        var start = ordered[0].StartUtc;
        if (start.ToUnixTimeSeconds() % 300 != 0) return null;
        for (var i = 0; i < ordered.Length; i++)
            if (ordered[i].StartUtc != start.AddMinutes(i)) return null;

        decimal? volume = ordered.All(x => x.Volume.HasValue) ? ordered.Sum(x => x.Volume!.Value) : null;
        // A full set of timestamps does not repair sparse or unverified input.
        var quality = ordered.Any(x => !x.IsFinal || x.DataQuality == CandleDataQuality.Unknown)
            ? CandleDataQuality.Unknown
            : ordered.Any(x => x.DataQuality == CandleDataQuality.Sparse)
                ? CandleDataQuality.Sparse : CandleDataQuality.Complete;
        return new MarketCandle(ordered[0].Symbol, CandleInterval.FiveMinutes, start,
            ordered[0].Open, ordered.Max(x => x.High), ordered.Min(x => x.Low), ordered[^1].Close,
            volume, ordered.All(x => x.IsFinal), quality,
            ordered.Sum(x => x.ObservedTickCount));
    }
}
