using System.Threading.Channels;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class PredictionSchedule(NseCalendar calendar, TimeProvider clock)
{
    private readonly Channel<DateTimeOffset> _queue = Channel.CreateBounded<DateTimeOffset>(
        new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly object _sync = new();
    private DateTimeOffset? _latest;
    public IAsyncEnumerable<DateTimeOffset> ReadAsync(CancellationToken token) => _queue.Reader.ReadAllAsync(token);

    public bool TrySchedule(MarketCandle candle)
    {
        var now = clock.GetUtcNow();
        if (candle.DataQuality != CandleDataQuality.Complete || candle.ObservedTickCount <= 0 ||
            !calendar.ValidBar(candle, now) || now >= candle.EndTimeUtc.AddMinutes(5)) return false;
        var minutes = (candle.StartUtc - NseCalendar.Open(NseCalendar.Date(candle.StartUtc))).TotalMinutes;
        if (minutes is < 245 or > 365) return false;
        lock (_sync)
        {
            if (_latest >= candle.StartUtc || !_queue.Writer.TryWrite(candle.StartUtc)) return false;
            _latest = candle.StartUtc;
            return true;
        }
    }
}
