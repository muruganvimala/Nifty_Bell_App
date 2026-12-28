using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed record TickProcessingResult(bool Accepted, bool Duplicate, bool OutOfOrder,
    bool OutsideSession, string? Error, IReadOnlyList<MarketCandle> FinalizedCandles);

public sealed class OneMinuteAggregator
{
    private static readonly TimeZoneInfo IndiaTimeZone = ResolveIndiaTimeZone();
    private readonly object _sync = new();
    private readonly SortedDictionary<DateTimeOffset, List<MarketTick>> _openMinutes = new();
    private readonly HashSet<string> _eventIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _eventOrder = new();
    internal static readonly TimeSpan ArrivalGrace = TimeSpan.FromSeconds(2);
    private readonly int _dedupeCapacity;
    private DateTimeOffset? _lastFinalizedStartUtc;
    private DateTimeOffset? _lastAcceptedTickUtc;
    private int _duplicateCount;
    private int _outOfOrderCount;
    private int _missingMinuteCount;
    private DateTimeOffset? _lastGapUtc;

    private readonly NseCalendar _calendar;
    private readonly string _symbol;
    public OneMinuteAggregator(int dedupeCapacity = 50_000, NseCalendar? calendar = null, string symbol = "NIFTY")
    {
        if (dedupeCapacity < 100) throw new ArgumentOutOfRangeException(nameof(dedupeCapacity));
        _calendar = calendar ?? new NseCalendar();
        _symbol = symbol;
        _dedupeCapacity = dedupeCapacity;
    }

    public DateTimeOffset? LastFinalizedStartUtc { get { lock (_sync) return _lastFinalizedStartUtc; } }
    public DateTimeOffset? LastAcceptedTickUtc { get { lock (_sync) return _lastAcceptedTickUtc; } }
    public int DuplicateCount { get { lock (_sync) return _duplicateCount; } }
    public int OutOfOrderCount { get { lock (_sync) return _outOfOrderCount; } }
    public int MissingMinuteCount { get { lock (_sync) return _missingMinuteCount; } }
    public DateTimeOffset? LastGapUtc { get { lock (_sync) return _lastGapUtc; } }

    public TickProcessingResult Process(MarketTick tick, DateTimeOffset nowUtc, TimeSpan? lateArrivalGrace = null)
    {
        if (nowUtc.Offset != TimeSpan.Zero) throw new ArgumentException("nowUtc must be UTC.", nameof(nowUtc));
        var finalized = new List<MarketCandle>();
        lock (_sync)
        {
            var grace = lateArrivalGrace ?? ArrivalGrace;
            finalized.AddRange(FinalizeDueCore(nowUtc - grace));
            try { tick.Validate(); }
            catch (ArgumentException exception)
            {
                return new TickProcessingResult(false, false, false, false, exception.Message, finalized);
            }
            if (tick.Price <= 0)
                return new TickProcessingResult(false, false, false, false, "Tick price must be greater than zero.", finalized);
            if (!_eventIds.Add(tick.EventId))
            {
                _duplicateCount++;
                return new TickProcessingResult(false, true, false, false, null, finalized);
            }
            _eventOrder.Enqueue(tick.EventId);
            while (_eventOrder.Count > _dedupeCapacity) _eventIds.Remove(_eventOrder.Dequeue());

            var local = TimeZoneInfo.ConvertTime(tick.TimestampUtc, IndiaTimeZone);
            var day = DateOnly.FromDateTime(local.DateTime);
            if (local.Date != TimeZoneInfo.ConvertTime(nowUtc, IndiaTimeZone).Date ||
                !_calendar.IsTradingDay(day) || tick.TimestampUtc < NseCalendar.Open(day) || tick.TimestampUtc >= NseCalendar.Close(day,_symbol))
                return new TickProcessingResult(false, false, false, true, null, finalized);

            var minute = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Unspecified);
            var minuteStartUtc = new DateTimeOffset(minute, IndiaTimeZone.GetUtcOffset(minute)).ToUniversalTime();
            if (_lastFinalizedStartUtc.HasValue && minuteStartUtc <= _lastFinalizedStartUtc.Value)
                return new TickProcessingResult(false, false, true, false, "Tick arrived after its minute was finalized.", finalized);
            var outOfOrder = _lastAcceptedTickUtc.HasValue && tick.TimestampUtc < _lastAcceptedTickUtc.Value;
            if (outOfOrder) _outOfOrderCount++;
            if (!_openMinutes.TryGetValue(minuteStartUtc, out var items))
            {
                items = [];
                _openMinutes.Add(minuteStartUtc, items);
            }
            items.Add(tick);
            if (!_lastAcceptedTickUtc.HasValue || tick.TimestampUtc > _lastAcceptedTickUtc.Value)
                _lastAcceptedTickUtc = tick.TimestampUtc;
            return new TickProcessingResult(true, false, outOfOrder, false, null, finalized);
        }
    }

    public IReadOnlyList<MarketCandle> FinalizeDue(DateTimeOffset nowUtc, TimeSpan? lateArrivalGrace = null)
    {
        if (nowUtc.Offset != TimeSpan.Zero) throw new ArgumentException("nowUtc must be UTC.", nameof(nowUtc));
        lock (_sync) return FinalizeDueCore(nowUtc - (lateArrivalGrace ?? ArrivalGrace));
    }

    private IReadOnlyList<MarketCandle> FinalizeDueCore(DateTimeOffset cutoffUtc)
    {
        var previousWatermark = _lastFinalizedStartUtc;
        var ready = _openMinutes.Where(x => x.Key.AddMinutes(1) <= cutoffUtc).ToArray();
        var candles = new List<MarketCandle>(ready.Length);
        foreach (var (start, observations) in ready)
        {
            _openMinutes.Remove(start);
            var ordered = observations.OrderBy(x => x.TimestampUtc)
                .ThenBy(x => x.SequenceNumber ?? long.MaxValue).ToArray();
            // SmartAPI index LTP mode does not provide reliable traded volume.
            decimal? measured = _symbol == "BEL" && ordered.All(x => x.Symbol == "BEL" && x.IncrementalVolume.HasValue)
                ? ordered.Sum(x => x.IncrementalVolume!.Value) : null;
            candles.Add(new MarketCandle(_symbol, CandleInterval.OneMinute, start,
                ordered[0].Price, ordered.Max(x => x.Price), ordered.Min(x => x.Price), ordered[^1].Price,
                volume: measured, isFinal: true,
                dataQuality: ordered.Length == 1 || (_symbol == "BEL" && measured == null) ? CandleDataQuality.Sparse : CandleDataQuality.Observed,
                observedTickCount: ordered.Length));
            _lastFinalizedStartUtc = start;
        }
        AdvanceFinalizedWatermark(cutoffUtc, previousWatermark, ready.Select(x => x.Key).ToHashSet());
        return candles;
    }

    private void AdvanceFinalizedWatermark(DateTimeOffset cutoffUtc, DateTimeOffset? previousWatermark,
        HashSet<DateTimeOffset> observedStarts)
    {
        var local = TimeZoneInfo.ConvertTime(cutoffUtc, IndiaTimeZone);
        if (!_calendar.IsTradingDay(DateOnly.FromDateTime(local.DateTime))) return;
        var localTime = TimeOnly.FromDateTime(local.DateTime);
        if (localTime < new TimeOnly(9, 16)) return;
        var minute = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Unspecified)
            .AddMinutes(-1);
        var sessionCloseLastMinute = new DateTime(local.Year, local.Month, local.Day, 15, 29, 0, DateTimeKind.Unspecified);
        if (minute > sessionCloseLastMinute) minute = sessionCloseLastMinute;
        var watermark = new DateTimeOffset(minute, IndiaTimeZone.GetUtcOffset(minute)).ToUniversalTime();
        if (previousWatermark.HasValue && watermark > previousWatermark.Value)
        {
            var previousLocal = TimeZoneInfo.ConvertTime(previousWatermark.Value, IndiaTimeZone);
            if (previousLocal.Date == local.Date)
            {
                var missing = 0;
                DateTimeOffset? firstMissing = null;
                for (var expected = previousWatermark.Value.AddMinutes(1); expected <= watermark; expected = expected.AddMinutes(1))
                {
                    if (observedStarts.Contains(expected)) continue;
                    missing++;
                    firstMissing ??= expected;
                }
                _missingMinuteCount += missing;
                if (firstMissing.HasValue) _lastGapUtc = firstMissing;
            }
        }
        if (!_lastFinalizedStartUtc.HasValue || watermark > _lastFinalizedStartUtc.Value)
            _lastFinalizedStartUtc = watermark;
    }

    private static TimeZoneInfo ResolveIndiaTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
    }
}

public sealed record FiveMinuteAggregationResult(MarketCandle? Candle, bool MissingConstituent, DateTimeOffset? BucketStartUtc);

public sealed record MarketTickProcessorResult(TickProcessingResult Tick,
    IReadOnlyList<MarketCandle> FinalizedCandles, bool MissingDataDetected);

public sealed class MarketTickProcessor(OneMinuteAggregator oneMinute, FiveMinuteAggregator fiveMinute)
{
    private readonly object _sync = new();
    private int _reportedMissingMinutes;
    public int MissingMinuteCount => oneMinute.MissingMinuteCount;
    public DateTimeOffset? LastGapUtc => oneMinute.LastGapUtc;
    public DateTimeOffset? LastAcceptedTickUtc => oneMinute.LastAcceptedTickUtc;

    public MarketTickProcessorResult Process(MarketTick tick, DateTimeOffset nowUtc)
    {
        lock (_sync)
        {
        var result = oneMinute.Process(tick, nowUtc);
        var completed = CompleteMinutes(result.FinalizedCandles, nowUtc - OneMinuteAggregator.ArrivalGrace);
        return new MarketTickProcessorResult(result, completed.Candles,
            completed.Missing || HasNewMissingMinutes() || (result.OutOfOrder && !result.Accepted));
        }
    }

    public MarketTickProcessorResult FinalizeDue(DateTimeOffset nowUtc)
    {
        lock (_sync)
        {
        var candles = oneMinute.FinalizeDue(nowUtc);
        var completed = CompleteMinutes(candles, nowUtc - OneMinuteAggregator.ArrivalGrace);
        return new MarketTickProcessorResult(
            new TickProcessingResult(false, false, false, false, null, candles),
            completed.Candles, completed.Missing || HasNewMissingMinutes());
        }
    }

    public MarketTickProcessorResult Flush(DateTimeOffset nowUtc)
    {
        lock (_sync)
        {
        var candles = oneMinute.FinalizeDue(nowUtc, TimeSpan.Zero).ToList();
        var completed = CompleteMinutes(candles, nowUtc);
        var missing = completed.Missing;
        var expired = fiveMinute.FlushExpired(nowUtc);
        if (expired.Candle is not null) completed.Candles.Add(expired.Candle);
        return new MarketTickProcessorResult(
            new TickProcessingResult(false, false, false, false, null, candles),
            completed.Candles, missing || expired.MissingConstituent || HasNewMissingMinutes());
        }
    }

    private bool HasNewMissingMinutes()
    {
        var current = oneMinute.MissingMinuteCount;
        if (current <= _reportedMissingMinutes) return false;
        _reportedMissingMinutes = current;
        return true;
    }

    private (List<MarketCandle> Candles, bool Missing) CompleteMinutes(
        IReadOnlyCollection<MarketCandle> minutes, DateTimeOffset nowUtc)
    {
        var result = new List<MarketCandle>();
        var missing = false;
        foreach (var minute in minutes)
        {
            result.Add(minute);
            var aggregate = fiveMinute.AddFinalizedMinute(minute, nowUtc);
            missing |= aggregate.MissingConstituent;
            if (aggregate.Candle is not null) result.Add(aggregate.Candle);
        }
        var expired = fiveMinute.FlushExpired(nowUtc);
        missing |= expired.MissingConstituent;
        if (expired.Candle is not null) result.Add(expired.Candle);
        return (result, missing);
    }
}

public sealed class FiveMinuteAggregator
{
    private static readonly TimeZoneInfo IndiaTimeZone = ResolveIndiaTimeZone();
    private readonly object _sync = new();
    private readonly List<MarketCandle> _constituents = [];
    private DateTimeOffset? _bucketStartUtc;
    private DateTimeOffset? _lastFinalizedBucketStartUtc;

    public FiveMinuteAggregationResult AddFinalizedMinute(MarketCandle minute, DateTimeOffset nowUtc)
    {
        if (minute.Interval != CandleInterval.OneMinute || !minute.IsFinal)
            throw new ArgumentException("Only finalized 1-minute candles can be aggregated.", nameof(minute));
        if (nowUtc.Offset != TimeSpan.Zero) throw new ArgumentException("nowUtc must be UTC.", nameof(nowUtc));
        lock (_sync)
        {
            var bucketStart = GetBucketStart(minute.StartUtc);
            if (_lastFinalizedBucketStartUtc.HasValue && bucketStart <= _lastFinalizedBucketStartUtc.Value)
                return new FiveMinuteAggregationResult(null, false, bucketStart);
            var missing = false;
            if (_bucketStartUtc.HasValue && bucketStart != _bucketStartUtc.Value)
            {
                missing = _constituents.Count != 5;
                _constituents.Clear();
            }
            _bucketStartUtc = bucketStart;
            if (!_constituents.Any(x => x.StartUtc == minute.StartUtc)) _constituents.Add(minute);
            _constituents.Sort((left, right) => left.StartUtc.CompareTo(right.StartUtc));

            if (_constituents.Count < 5 || nowUtc < bucketStart.AddMinutes(5))
                return new FiveMinuteAggregationResult(null, missing, bucketStart);
            var result = CandleAggregation.ToFiveMinute(_constituents);
            _constituents.Clear();
            _lastFinalizedBucketStartUtc = bucketStart;
            _bucketStartUtc = null;
            return new FiveMinuteAggregationResult(result, result is null || missing, bucketStart);
        }
    }

    public FiveMinuteAggregationResult FlushExpired(DateTimeOffset nowUtc)
    {
        if (nowUtc.Offset != TimeSpan.Zero) throw new ArgumentException("nowUtc must be UTC.", nameof(nowUtc));
        lock (_sync)
        {
            if (!_bucketStartUtc.HasValue || nowUtc < _bucketStartUtc.Value.AddMinutes(5))
                return new FiveMinuteAggregationResult(null, false, _bucketStartUtc);
            var start = _bucketStartUtc;
            var result = CandleAggregation.ToFiveMinute(_constituents);
            var missing = result is null;
            _constituents.Clear();
            _lastFinalizedBucketStartUtc = start;
            _bucketStartUtc = null;
            return new FiveMinuteAggregationResult(result, missing, start);
        }
    }

    private static DateTimeOffset GetBucketStart(DateTimeOffset minuteStartUtc)
    {
        var local = TimeZoneInfo.ConvertTime(minuteStartUtc, IndiaTimeZone);
        var sessionOpen = new DateTime(local.Year, local.Month, local.Day, 9, 15, 0, DateTimeKind.Unspecified);
        var elapsed = (int)(local.DateTime - sessionOpen).TotalMinutes;
        var aligned = sessionOpen.AddMinutes(Math.Max(0, elapsed / 5 * 5));
        return new DateTimeOffset(aligned, IndiaTimeZone.GetUtcOffset(aligned)).ToUniversalTime();
    }

    private static TimeZoneInfo ResolveIndiaTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
    }
}
