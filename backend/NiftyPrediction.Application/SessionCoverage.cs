using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed record SessionCoverage(DateOnly TradingDate, string State, int Expected,
    IReadOnlyList<DateTimeOffset> MissingOrInvalidUtc);

public sealed class SessionCoverageMonitor(NseCalendar calendar)
{
    private readonly HashSet<DateOnly> _observedGaps = [];
    private readonly object _sync = new();

    public SessionCoverage Check(DateOnly day, IEnumerable<MarketCandle> candles, DateTimeOffset now)
    {
        if (!calendar.IsTradingDay(day)) return new(day, "NonTradingDay", 0, []);
        var open = NseCalendar.Open(day);
        // Allow the live finalizer's arrival grace before reporting a missing bucket.
        var expected = Math.Clamp((int)((now - OneMinuteAggregator.ArrivalGrace - open).TotalMinutes / 5), 0, NseCalendar.Minutes(day,"NIFTY")/5);
        if (expected == 0) return new(day, "WaitingForClose", 0, []);
        var valid = candles.GroupBy(c => c.StartUtc)
            .Where(g => g.Count() == 1 && calendar.ValidBar(g.First(), now)).Select(g => g.Key).ToHashSet();
        var missing = Enumerable.Range(0, expected).Select(i => open.AddMinutes(5 * i))
            .Where(t => !valid.Contains(t)).ToArray();
        lock (_sync)
        {
            if (missing.Length > 0) _observedGaps.Add(day);
            var state = missing.Length > 0 ? "RecoveryRequired" :
                _observedGaps.Contains(day) ? "Recovered" : "Healthy";
            return new(day, state, expected, missing);
        }
    }
}
