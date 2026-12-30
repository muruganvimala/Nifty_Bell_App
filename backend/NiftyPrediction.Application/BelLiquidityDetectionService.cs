using System.Diagnostics;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

// All calls serialized by the same Phase 3 reader lock. No IO on this path.
public sealed class BelLiquidityDetectionService(LiquidityOptions options,OrderFlowOptions flowOptions,
    ILiquidityCalculator calculator,ILiquidityStatisticsService stats,ILiquidityEventDetector events,
    TimeProvider clock) : IBelLiquidityDetectionService
{
    private MarketDepthSnapshot? _previous;
    private LiquidityDetectionResult? _latest;
    private LiquidityRollingStatistics[] _windows=[];
    private long _processed,_errors,_breaks;
    private double _elapsed;
    private string? _reason;
    public bool Enabled=>options.Enabled && flowOptions.Enabled;
    public LiquidityDetectionResult? Current=>_latest;
    public double? Coverage=>_windows.FirstOrDefault()?.Coverage;
    public EventChange[] DrainChanges()=>events.DrainChanges();

    public void Reset(string reason)
    {
        if (!Enabled) return;
        if (_previous!=null) _breaks++;
        _previous=null;
        _reason=reason;
        _latest=null;
        _windows=[];
        calculator.Reset();
        stats.Reset();
        events.Invalidate(clock.GetUtcNow(),reason);
    }

    public void Accept(MarketDepthSnapshot book,OrderBookImbalanceResult obi,OrderFlowSnapshot? flow)
    {
        if (!Enabled) return;
        long start=Stopwatch.GetTimestamp();
        _processed++;
        try
        {
            var at=book.ReceivedTimestampUtc;
            var now=clock.GetUtcNow();
            if (book.DataQuality!=MarketDepthQuality.VALID || book.BidLevels.Count!=5 ||
                book.AskLevels.Count!=5 || obi.Spread is not >0 || book.ExchangeTimestampUtc>at ||
                at>now || book.Symbol!="BEL" || (now-book.ExchangeTimestampUtc).TotalMilliseconds>
                flowOptions.MaximumSnapshotGapMilliseconds)
            { Reset("UNUSABLE_BOOK"); return; }
            if (_previous is {} old && (flow==null || flow.PreviousExchangeTimestampUtc!=old.ExchangeTimestampUtc ||
                flow.PreviousSequenceNumber!=old.SequenceNumber || at<old.ReceivedTimestampUtc ||
                book.ExchangeTimestampUtc<old.ExchangeTimestampUtc ||
                book.SequenceNumber.HasValue!=old.SequenceNumber.HasValue || book.SequenceNumber<=old.SequenceNumber ||
                NseCalendar.Date(at)!=NseCalendar.Date(old.ReceivedTimestampUtc) ||
                (at-old.ReceivedTimestampUtc).TotalMilliseconds>flowOptions.MaximumSnapshotGapMilliseconds))
                Reset("SEGMENT_BREAK");
            if (flow!=null && (flow.SequenceNumber!=book.SequenceNumber || flow.Symbol!=book.Symbol ||
                flow.ExchangeTimestampUtc!=book.ExchangeTimestampUtc || flow.ReceivedTimestampUtc!=at ||
                flow.BestBid!=obi.BestBid || flow.BestAsk!=obi.BestAsk))
            { Reset("UNALIGNED_FLOW"); return; }
            _windows=stats.Observe(at,obi);
            if (_previous!=null && flow!=null)
            {
                _latest=calculator.Calculate(_previous,book,obi,flow,_windows[0],stats.CompareSpread(obi.Spread.Value),now);
                events.Update(_latest);
            }
            _previous=book;
        }
        catch(Exception) { _errors++; Reset("CALCULATION_ERROR"); }
        finally { _elapsed+=Stopwatch.GetElapsedTime(start).TotalMicroseconds; }
    }

    public LiquidityView Read(BelDepthStatus depth)
    {
        bool off=!Enabled || depth.CollectorStatus=="DISABLED";
        bool stale=depth.DataQuality==MarketDepthQuality.STALE ||
            depth.DataAgeMilliseconds>flowOptions.MaximumSnapshotGapMilliseconds;
        if (!off && _previous!=null && (stale || depth.DataQuality!=MarketDepthQuality.VALID))
            Reset(stale?"STALE":depth.DataQuality.ToString());
        var diag=new LiquidityDiagnostics(_processed,_breaks,stats.EvictedObservations,depth.Dropped,
            _errors,_processed==0?null:_elapsed/_processed,_reason,events.Created,events.Suppressed,events.Evicted);
        string state=off?"DISABLED":stale?"STALE":depth.CollectorStatus;
        var quality=off?LiquidityQuality.UNAVAILABLE:stale?LiquidityQuality.STALE:
            _latest?.DataQuality??(_previous==null?LiquidityQuality.UNAVAILABLE:LiquidityQuality.INSUFFICIENT_DATA);
        var reason=off?"DISABLED":stale?"STALE":_latest!=null?_latest.MissingDataReason:
            _previous!=null?"BASELINE":_reason??"NO_DEPTH";
        var windows=_latest is not {} current?_windows:_windows.Select(w=>w with
        {
            BidDropPercent=LiquiditySide.Drop(w.MedianBid,current.Snapshot.Bid.VisibleQuantity),
            AskDropPercent=LiquiditySide.Drop(w.MedianAsk,current.Snapshot.Ask.VisibleQuantity)
        }).ToArray();
        return new(new("BEL",state,quality,reason,off?null:depth.DataAgeMilliseconds,diag),
            _latest,windows,events.Active,events.History);
    }
}
