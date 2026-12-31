using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class InMemoryMarketDepthSnapshotStore : IMarketDepthSnapshotStore
{
    private readonly ConcurrentDictionary<string,MarketDepthSnapshot> _books=new(StringComparer.Ordinal);
    public MarketDepthSnapshot? Latest(string symbol)=>_books.GetValueOrDefault(symbol);
    public void Put(MarketDepthSnapshot snapshot)=>_books[snapshot.Symbol]=snapshot;
    public void Clear(string symbol)=>_books.TryRemove(symbol,out _);
}

public sealed class BelMarketDepthService(MarketDepthOptions options,NseCalendar calendar,TimeProvider clock,
    IMarketDepthSnapshotStore store,IOrderBookImbalanceCalculator calculator,
    BelMarketDepthStatisticsService statistics, IBelOrderFlowService? flow=null,
    IBelLiquidityDetectionService? liquidity=null,IMarketDataArchive? archive=null,
    BelMicrostructureFeatureService? micro=null,BelMicrostructureFeatureOptions? microOptions=null)
    : BackgroundService, IBelMarketDepthService, IOrderFlowReader, ILiquidityReader
{
    private readonly record struct Frame(int Epoch,long Loss,byte[] Bytes,DateTimeOffset Received);
    private readonly Channel<Frame> _queue=Channel.CreateBounded<Frame>(
        new BoundedChannelOptions(options.ChannelCapacity) {SingleReader=true, FullMode=BoundedChannelFullMode.Wait});
    private readonly object _sync=new();
    private readonly long[] _counts=new long[Enum.GetValues<MarketDepthQuality>().Length];
    private SmartApiMarketDepthParser? _parser;
    private OrderBookImbalanceResult? _result;
    private MarketDepthQuality _quality,_last;
    private int _epoch;
    private long _lost,_seenLoss,_gaps,_connections,_errors;
    private readonly Dictionary<string,long> _rejections=[];
    private string? _lastRejection;
    private void RecordRejection(string reason)
    {
        _lastRejection=reason;
        _rejections[reason]=_rejections.GetValueOrDefault(reason)+1;
    }
    private DateTimeOffset? _lastExchange,_lastReceived;
    public bool Enabled=>options.Enabled;
    private void Capture(string? reason,MarketDepthSnapshot? book=null,long count=1)
    {
        if (archive?.Enabled!=true) return;
        var f=book==null?null:flow?.Read(Read(false).Status);
        var l=book==null?null:liquidity?.Current;
        archive.TryAppend(new(book,book==null?null:_result,f,l,liquidity?.Coverage,
            liquidity?.DrainChanges()??[],clock.GetUtcNow(),reason,count));
    }

    private void Clear(MarketDepthQuality quality,string? reason=null,long count=1)
    {
        micro?.Reset(reason??quality.ToString());
        flow?.Reset(reason??quality.ToString());
        liquidity?.Reset(reason??quality.ToString());
        Capture(reason=="CONNECTED" && _connections>1?"RECONNECT":reason??quality.ToString(),null,count);
        store.Clear("BEL");
        _result=null;
        _quality=quality;
        statistics.Reset();
    }

    private void Reject(MarketDepthQuality quality,string reason)
    {
        micro?.Reset(reason);
        RecordRejection(reason);
        // The last accepted snapshot remains usable only until its original freshness deadline.
        flow?.Reset(reason);
        liquidity?.Reset(reason);
        statistics.Reset();
        Capture(reason);
        if(store.Latest("BEL")==null) _quality=quality;
    }

    public void Connected(string token)
    {
        if(!Enabled) return;
        lock(_sync)
        {
            Interlocked.Increment(ref _epoch);
            _connections++;
            _parser=new(token,calendar,options);
            _lastExchange=_lastReceived=null;
            _seenLoss=Interlocked.Read(ref _lost);
            Clear(MarketDepthQuality.UNAVAILABLE,"CONNECTED");
        }
    }

    public void Disconnected()
    {
        lock(_sync)
        {
            Interlocked.Increment(ref _epoch);
            _parser=null;
            _lastExchange=_lastReceived=null;
            Clear(MarketDepthQuality.UNAVAILABLE,"DISCONNECTED");
        }
    }

    // The socket factory transfers ownership of a new frame array. Never wait on a reader here.
    public bool TrySubmit(byte[] payload,DateTimeOffset receivedUtc)
    {
        if(!Enabled || Volatile.Read(ref _parser)==null) return false;
        var frame=new Frame(Volatile.Read(ref _epoch),Interlocked.Read(ref _lost),payload,receivedUtc);
        if(_queue.Writer.TryWrite(frame)) return true;
        Interlocked.Increment(ref _lost);
        return false;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!Enabled) return;
        try
        {
            await foreach(var item in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                lock(_sync)
                {
                    if(item.Epoch!=_epoch || _parser==null || item.Loss!=Interlocked.Read(ref _lost)) continue;
                    try
                    {
                        if(item.Loss!=_seenLoss)
                        {
                            var lost=item.Loss-_seenLoss;
                            _seenLoss=item.Loss;
                            _gaps++;
                            Clear(MarketDepthQuality.UNAVAILABLE,"QUEUE_OVERFLOW",lost);
                        }
                        var quality=_parser.Parse(item.Bytes,item.Received,out var snapshot,out var gap);
                        if(snapshot!=null && (clock.GetUtcNow()-snapshot.ExchangeTimestampUtc).TotalMilliseconds>
                            options.StaleAfterMilliseconds)
                        {
                            quality=MarketDepthQuality.STALE;
                            snapshot=null;
                        }
                        _last=quality;
                        _counts[(int)quality]++;
                        if(quality is MarketDepthQuality.DUPLICATE or MarketDepthQuality.OUT_OF_ORDER)
                        { var reason=_parser.LastRejectionReason??quality.ToString();RecordRejection(reason);Capture(reason);continue; }
                        if(snapshot==null)
                        {
                            if(quality==MarketDepthQuality.INVALID) _errors++;
                            if(quality==MarketDepthQuality.MARKET_CLOSED) {RecordRejection(quality.ToString());Clear(quality);}
                            else Reject(quality,_parser.LastRejectionReason??quality.ToString());
                            continue;
                        }
                        if(gap || (item.Received-_lastReceived)?.TotalMilliseconds>options.StaleAfterMilliseconds)
                        {
                            statistics.Reset();
                            flow?.Reset("DEPTH_GAP");
                            liquidity?.Reset("DEPTH_GAP");
                            Capture("DEPTH_GAP");
                            _gaps++;
                        }
                        var result=calculator.Calculate(snapshot);
                        statistics.Add(snapshot.ReceivedTimestampUtc,result);
                        store.Put(snapshot);
                        _lastExchange=snapshot.ExchangeTimestampUtc;
                        _lastReceived=snapshot.ReceivedTimestampUtc;
                        _quality=quality;
                        _result=result;
                        flow?.Accept(snapshot);
                        if (liquidity?.Enabled==true) liquidity.Accept(snapshot,result,flow?.Current);
                        if(microOptions?.Enabled==true && micro!=null && archive?.Enabled==true)
                        {
                            var now=clock.GetUtcNow();
                            var feature=micro.Add(snapshot,result,flow?.Current,liquidity?.Current,now,now,now,"PROSPECTIVE_OBSERVATION");
                            if(feature!=null)archive.TryAppend(new(null,null,null,null,null,[],now,Regime:new("bel_microstructure_features",
                                snapshot.ExchangeTimestampUtc,now,feature.Quality,snapshot.Source,feature.SegmentId,feature,null)));
                        }
                        Capture(quality==MarketDepthQuality.PARTIAL?"PARTIAL":null,snapshot);
                    }
                    catch(Exception)
                    {
                        _errors++;
                        _last=MarketDepthQuality.INVALID;
                        Reject(_last,"INVALID_PROCESSING");
                    }
                }
            }
        }
        finally { _queue.Writer.TryComplete(); Disconnected(); }
    }

    public MicroContext? CaptureContext(bool windows=false)
    {
        lock(_sync)
        {
            var depth=Read(windows);
            if(depth.Snapshot is not {} b) return null;
            var ofi=flow==null?null:ReadFlow().Latest;
            var liq=liquidity==null?null:ReadLiquidity().Latest;
            var t=b.ExchangeTimestampUtc;
            var now=clock.GetUtcNow();
            return new(t,now,depth.Imbalance?.Obi5,
                ofi?.ExchangeTimestampUtc==t && ofi.SequenceNumber==b.SequenceNumber?ofi:null,
                liq?.Snapshot.ExchangeTimestampUtc==t && liq.Snapshot.SequenceNumber==b.SequenceNumber &&
                liq.Snapshot.AvailableAtUtc<=now?liq:null)
            {
                Book=windows?depth.Imbalance:null,
                DepthWindows=windows?depth.Statistics.Where(x=>x.Coverage>=.9 && x.ValidObservationCount>=2).ToArray():null,
                FlowWindows=windows && ofi?.ExchangeTimestampUtc==t?ReadFlow().Statistics
                    .Where(x=>x.DataQuality==OrderFlowQuality.VALID && x.Coverage>=.9).ToArray():null,
                LiquidityWindows=windows && liq?.Snapshot.ExchangeTimestampUtc==t?ReadLiquidity().Statistics
                    .Where(x=>x.DataQuality==LiquidityQuality.VALID && x.Coverage>=.9).ToArray():null
            };
        }
    }

    public LiquidityView ReadLiquidity()
    {
        lock (_sync)
            return (liquidity ?? throw new InvalidOperationException("Missing liquidity service.")).Read(Read(false).Status);
    }

    public FlowView ReadFlow()
    {
        lock (_sync)
            return (flow ?? throw new InvalidOperationException("Missing OFI service.")).Read(Read(false).Status);
    }

    public BelDepthView Read(bool includeStatistics=true)
    {
        lock(_sync)
        {
            var now=clock.GetUtcNow();
            var day=NseCalendar.Date(now);
            var open=NseCalendar.Open(day);
            bool closed=!calendar.IsTradingDay(day) || now<open || now>=NseCalendar.Close(day);
            long dropped=Interlocked.Read(ref _lost);
            var snapshot=store.Latest("BEL");
            var age=(now-_lastExchange)?.TotalMilliseconds;
            var quality=!Enabled?MarketDepthQuality.UNAVAILABLE:
                closed?MarketDepthQuality.MARKET_CLOSED:
                _parser==null || _seenLoss!=dropped?MarketDepthQuality.UNAVAILABLE:
                snapshot!=null && (age<0 || age>options.StaleAfterMilliseconds || snapshot.ReceivedTimestampUtc>now)
                    ? MarketDepthQuality.STALE : _quality;
            bool usable=quality is MarketDepthQuality.VALID or MarketDepthQuality.PARTIAL;
            var classification=usable?_result!.Classification:
                quality==MarketDepthQuality.STALE?"STALE":"UNAVAILABLE";
            string state=!Enabled?"DISABLED":closed?"MARKET_CLOSED":_parser==null?"DISCONNECTED":
                usable?"RECEIVING":quality==MarketDepthQuality.STALE?"STALE":"WAITING";
            var counts=Enum.GetValues<MarketDepthQuality>().ToDictionary(q=>q.ToString(),q=>_counts[(int)q]);
            var status=new BelDepthStatus("BEL",state,quality,classification,age,
                (_lastReceived-_lastExchange)?.TotalMilliseconds,
                _counts[(int)MarketDepthQuality.VALID]+_counts[(int)MarketDepthQuality.PARTIAL],
                dropped,_gaps,Math.Max(0,_connections-1),_errors,_last,counts,statistics.Evicted)
                {RejectionCounts=new Dictionary<string,long>(_rejections),LastRejectionReason=_lastRejection};
            return new(status,usable?snapshot:null,usable?_result:null,
                includeStatistics && usable?statistics.Read(now):[]);
        }
    }
}
