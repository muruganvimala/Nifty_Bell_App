using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed record HistoricalCandleQualityCounts(int Accepted, int InvalidTimestamp,
    int OutsideRequestedRange, int OutOfSession, int InvalidIntervalOrIdentity,
    int InvalidOhlc, int InvalidVolume, int Incomplete, int Duplicate);

public sealed record HistoricalCandleQualityResult(IReadOnlyList<MarketCandle> Accepted,
    HistoricalCandleQualityCounts Counts);

public static class HistoricalCandleQualityValidator
{
    // Coverage of persisted observations is distinct from validation of a provider response.
    // Never relabel live observations as HistoricalValidated or modify the stored entity.
    public static HashSet<DateTimeOffset> ExistingValidStarts(string symbol,CandleInterval interval,DateOnly from,DateOnly to,
        IEnumerable<MarketCandle> rows,DateTimeOffset? nowUtc=null)=>rows.GroupBy(c=>c.StartUtc).Where(g=>g.Count()==1).Select(g=>g.Single())
        .Where(c=>c.Symbol==symbol&&c.Interval==interval&&c.StartUtc.Offset==TimeSpan.Zero&&NseCalendar.Date(c.StartUtc)>=from&&NseCalendar.Date(c.StartUtc)<=to&&
            NseCalendar.Contains(c.StartUtc,symbol,(int)interval)&&ObservationReport.Eligible(c)&&c.EndTimeUtc<=(nowUtc??DateTimeOffset.UtcNow)&&
            c.Low<=c.Open&&c.Open<=c.High&&c.Low<=c.Close&&c.Close<=c.High&&
            (symbol!="BEL"||c.Volume==decimal.Truncate(c.Volume!.Value)))
        .Select(c=>c.StartUtc).ToHashSet();

    public static HistoricalCandleQualityResult Validate(string symbol, CandleInterval interval,
        DateOnly fromDate, DateOnly toDate, IEnumerable<MarketCandle> response,
        DateTimeOffset? nowUtc = null)
    {
        var accepted = new List<MarketCandle>();
        var invalidIdentity = 0; var outsideRange = 0; var outOfSession = 0;
        var invalidOhlc = 0; var invalidVolume = 0; var incomplete = 0;
        var rows = response.ToArray();
        var duplicateKeys = rows.GroupBy(x => x.StartUtc).Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet();
        var duplicates = rows.Count(x => duplicateKeys.Contains(x.StartUtc));
        foreach (var candle in rows)
        {
            if (duplicateKeys.Contains(candle.StartUtc)) continue;
            if (candle.Symbol != symbol || candle.Interval != interval)
            { invalidIdentity++; continue; }
            if (candle.StartUtc.Offset != TimeSpan.Zero)
            { invalidIdentity++; continue; }
            if (NseCalendar.Date(candle.StartUtc) < fromDate || NseCalendar.Date(candle.StartUtc) > toDate)
            { outsideRange++; continue; }
            var day = NseCalendar.Date(candle.StartUtc);
            if (!NseCalendar.Known(day) || NseCalendar.Minutes(day, symbol) <= 0 ||
                !NseCalendar.Contains(candle.StartUtc, symbol, (int)interval))
            { outOfSession++; continue; }
            if (!candle.IsFinal || candle.EndTimeUtc > (nowUtc ?? DateTimeOffset.UtcNow))
            { incomplete++; continue; }
            if (candle.DataQuality != CandleDataQuality.HistoricalValidated)
            { invalidIdentity++; continue; }
            if (candle.Low <= 0 || candle.Low > candle.Open || candle.Open > candle.High ||
                candle.Low > candle.Close || candle.Close > candle.High)
            { invalidOhlc++; continue; }
            if (candle.Volume is < 0 || symbol == "BEL" && (candle.Volume is null or <= 0 || candle.Volume != decimal.Truncate(candle.Volume.Value)))
            { invalidVolume++; continue; }
            accepted.Add(candle);
        }
        accepted.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));
        return new HistoricalCandleQualityResult(accepted, new HistoricalCandleQualityCounts(accepted.Count,
            0, outsideRange, outOfSession, invalidIdentity, invalidOhlc, invalidVolume, incomplete, duplicates));
    }
}
