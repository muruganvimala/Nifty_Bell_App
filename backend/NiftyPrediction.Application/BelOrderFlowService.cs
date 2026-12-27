using System.Diagnostics;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

// Owned by the depth service. Accept, Reset and Read run under its single state lock.
public sealed class BelOrderFlowService(OrderFlowOptions options, IOrderFlowImbalanceCalculator calculator,
    IOrderFlowStatisticsService statistics, BelOrderFlowAccelerationService acceleration) : IBelOrderFlowService
{
    private MarketDepthSnapshot? _previous;
    private OrderFlowSnapshot? _latest;
    public OrderFlowSnapshot? Current => _latest;
    private OrderFlowRollingStatistics[] _windows=[];
    private decimal _cumulative;
    private long _accepted, _comparisons, _resets, _errors;
    private double _elapsed;
    private string? _reason;

    public void Reset(string reason)
    {
        if (!options.Enabled) return;
        if (_previous!=null) _resets++;
        _reason=reason;
        _previous=null;
        _latest=null;
        _windows=[];
        _cumulative=0;
        statistics.Reset();
        acceleration.Reset();
    }

    public void Accept(MarketDepthSnapshot book)
    {
        if (!options.Enabled) return;
        long started=Stopwatch.GetTimestamp();
        _accepted++;
        try { Process(book); }
        catch (Exception)
        {
            // An experimental feature must never stop snapshot or candle processing.
            _errors++;
            Reset("PROCESSING_ERROR");
        }
        finally { _elapsed+=Stopwatch.GetElapsedTime(started).TotalMicroseconds; }
    }

    private void Process(MarketDepthSnapshot b)
    {
        // The Phase 3 parser has already checked token, session, side and price ordering.
        if (b.Symbol!="BEL" || b.DataQuality!=MarketDepthQuality.VALID ||
            b.BidLevels.Count!=5 || b.AskLevels.Count!=5 || b.BidLevels[0].Price>=b.AskLevels[0].Price)
        {
            Reset("INCOMPLETE_OR_INVALID_BOOK");
            return;
        }
        var p=_previous;
        if (p!=null)
        {
            var dt=(b.ReceivedTimestampUtc-p.ReceivedTimestampUtc).TotalMilliseconds;
            var exchange=(b.ExchangeTimestampUtc-p.ExchangeTimestampUtc).TotalMilliseconds;
            if (NseCalendar.Date(b.ExchangeTimestampUtc)!=NseCalendar.Date(p.ExchangeTimestampUtc) ||
                b.InstrumentToken!=p.InstrumentToken || b.Exchange!=p.Exchange) Reset("SESSION_OR_INSTRUMENT");
            else if (exchange<0 || b.SequenceNumber<=p.SequenceNumber ||
                (exchange==0 && b.SequenceNumber==null && p.SequenceNumber==null)) return;
            else if (dt<0 || dt>options.MaximumSnapshotGapMilliseconds ||
                exchange>options.MaximumSnapshotGapMilliseconds ||
                b.SequenceNumber.HasValue!=p.SequenceNumber.HasValue ||
                b.SequenceNumber-p.SequenceNumber>1) Reset("DISCONTINUITY");
        }
        if (_previous is not {} prior) { _previous=b; return; }

        var flow=calculator.Calculate(prior,b);
        var dynamics=acceleration.Add(prior,b,flow.RawOfi);
        decimal depth=(decimal)prior.BidLevels[0].Quantity+prior.AskLevels[0].Quantity;
        _windows=statistics.Add(b.ReceivedTimestampUtc,flow,depth,dynamics.Acceleration);
        _cumulative+=flow.RawOfi;
        var elapsed=(b.ReceivedTimestampUtc-prior.ReceivedTimestampUtc).TotalSeconds;
        long? volume=b.CumulativeTradedVolume-prior.CumulativeTradedVolume;
        if (volume<0) volume=null;
        _latest=new(b.Symbol,b.ExchangeTimestampUtc,b.ReceivedTimestampUtc,prior.ExchangeTimestampUtc,
            b.SequenceNumber,prior.SequenceNumber,b.BidLevels[0].Price,b.AskLevels[0].Price,
            b.BidLevels[0].Quantity,b.AskLevels[0].Quantity,flow,_cumulative,
            _windows[0].NormalizedOfi,dynamics,b.LastTradedPrice,b.LastTradedQuantity,
            b.CumulativeTradedVolume,volume,elapsed>0?volume/elapsed:null);
        _comparisons++;
        _previous=b;
    }

    public FlowView Read(BelDepthStatus depth)
    {
        var diag=new OrderFlowDiagnostics(_accepted,_comparisons,_resets,_reason,_errors,
            _accepted>0?_elapsed/_accepted:null,depth.Dropped,depth.Gaps,
            depth.PacketCounts.GetValueOrDefault("DUPLICATE"),depth.PacketCounts.GetValueOrDefault("OUT_OF_ORDER"),
            depth.Reconnects);
        string state=options.Enabled?depth.CollectorStatus:"DISABLED";
        double? age=options.Enabled?depth.DataAgeMilliseconds:null;
        FlowView Empty(string reason,OrderFlowQuality quality=OrderFlowQuality.UNAVAILABLE) =>
            new(new("BEL",state,quality,false,age,quality switch
            {
                OrderFlowQuality.STALE=>OrderFlowClassification.STALE,
                OrderFlowQuality.BASELINE=>OrderFlowClassification.INSUFFICIENT_DATA,
                _=>OrderFlowClassification.UNAVAILABLE
            },null,reason,[],[],diag),null,[]);
        if (!options.Enabled || state=="DISABLED") return Empty("DISABLED");
        if (depth.DataQuality==MarketDepthQuality.STALE || age>options.MaximumSnapshotGapMilliseconds)
            return Empty("STALE",OrderFlowQuality.STALE);
        if (depth.DataQuality!=MarketDepthQuality.VALID || state!="RECEIVING")
            return Empty(depth.DataQuality.ToString(),depth.DataQuality==MarketDepthQuality.INVALID?
                OrderFlowQuality.INVALID:OrderFlowQuality.UNAVAILABLE);
        if (_latest is not {} current)
            return _previous==null?Empty(_reason??"NO_BOOK"):Empty("NEED_SECOND_BOOK",OrderFlowQuality.BASELINE);

        var w=_windows[0];
        decimal? ratio=w.SignedFlowRatio;
        var classification=OrderFlowClassification.INSUFFICIENT_DATA;
        var conditions=new List<string>();
        var conflicts=new List<string>();
        if (w.DataQuality==OrderFlowQuality.VALID && ratio is {} r)
        {
            int sign=Math.Sign(r);
            bool opposite=sign*Math.Sign(current.Flow.RawOfi)<0;
            if (opposite) conflicts.Add("LATEST_OPPOSES_WINDOW");
            if (sign*Math.Sign(current.Dynamics.MidChange)<0) conflicts.Add("MID_OPPOSES_WINDOW");
            conditions.Add($"SIGNED_RATIO_{w.WindowSeconds}S");
            if (current.Dynamics.Reversal) conditions.Add("RAW_SIGN_FLIP");
            classification=Math.Abs(r)<options.FlowThreshold ? OrderFlowClassification.NEUTRAL_FLOW :
                current.Dynamics.Reversal && opposite ?
                    (sign<0?OrderFlowClassification.FLOW_REVERSAL_UP:OrderFlowClassification.FLOW_REVERSAL_DOWN) :
                r>=options.StrongThreshold ? OrderFlowClassification.STRONG_BUY_FLOW :
                r<=-options.StrongThreshold ? OrderFlowClassification.STRONG_SELL_FLOW :
                r>0 ? OrderFlowClassification.BUY_FLOW : OrderFlowClassification.SELL_FLOW;
        }
        return new(new("BEL",state,w.DataQuality,true,age,classification,current.ReceivedTimestampUtc,
            w.MissingReason??classification.ToString(),conditions.ToArray(),conflicts.ToArray(),diag),current,_windows);
    }
}
