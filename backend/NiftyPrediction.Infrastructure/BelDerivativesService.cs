using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class DerivativeSubscriptions(DerivativeOptions o)
{
    private readonly BelOptionChainAssembler selector=new(o);
    private Dictionary<string,BelDerivativeInstrument> active=[];
    public BelDerivativeInstrument[] Active=>active.Values.ToArray();
    public int Usage {get;private set;}
    public string[] Changes(BelExpiryInformation? master,decimal? spot,int reserved)
    {
        var wanted=new Dictionary<string,BelDerivativeInstrument>();
        if(o.Enabled && master!=null)
        {
            if(o.EnableFutures)
                foreach(var i in master.Futures.Take(o.IncludeNextFuture?2:1)) wanted.Add(i.InstrumentToken,i);
            if(o.EnableOptions && spot>0)
                foreach(var i in selector.Select(master,spot.Value)) wanted.Add(i.InstrumentToken,i);
        }
        Usage=reserved+wanted.Count;
        if(Usage>Math.Min(o.TokenBudget,1000)) throw new InvalidOperationException("Subscription budget exceeded.");
        List<string> result=[];
        void Diff(int action,Dictionary<string,BelDerivativeInstrument> a,Dictionary<string,BelDerivativeInstrument> b)
        {
            var tokens=a.Where(x=>b.GetValueOrDefault(x.Key)!=x.Value).Select(x=>x.Key).ToArray();
            if(tokens.Length!=0) result.Add(JsonSerializer.Serialize(new {
                correlationID="d6"+Guid.NewGuid().ToString("N")[..8],action,
                @params=new {mode=3,tokenList=new[]{new {exchangeType=2,tokens}}}
            }));
        }
        Diff(0,active,wanted);
        Diff(1,wanted,active);
        active=wanted;
        return result.ToArray();
    }
}

public sealed class BelDerivativesService(DerivativeOptions o,IBelDerivativeInstrumentResolver resolver,
    NseCalendar calendar,TimeProvider clock,IBelFuturesService futures,IBelOptionsChainService options,
    IMarketDataArchive archive,BelMarketDepthService? depth=null,BelProviderGreeks? greeks=null,ObservationSignals? signals=null):BackgroundService
{
    private sealed record Work(byte[]? Payload,MarketTick? Spot,DateTimeOffset Received,long Epoch);
    private readonly Channel<Work> queue=Channel.CreateBounded<Work>(new BoundedChannelOptions(o.QueueCapacity){SingleReader=true});
    private readonly Dictionary<BelDerivativeInstrument,SmartApiMarketDepthParser> parsers=[];
    private readonly BelDerivativesDivergenceService divergence=new(o);
    private readonly DerivativeTape tape=new(o,calendar);
    private readonly object tapeGate=new();
    private volatile DerivativeView? latest;
    private volatile BelDerivativeInstrument[]? monitored;
    public void Monitor(BelDerivativeInstrument[] instruments)=>monitored=instruments;
    private long accepted,rejected,lost,archiveDrops,epoch,seen;
    private int peak;
    private string segment=Guid.NewGuid().ToString("N");
    private volatile string? reason;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,long> rejectionReasons=new();
    private volatile DerivativeRejection? lastRejection;
    public bool Enabled=>o.Enabled;
    public decimal? SpotForPlan=>latest?.Spot is {} s && tape.Quality(s,clock.GetUtcNow()).FreshQuote?s.LastTradedPrice:null;
    public int Planned {get;set;}
    public int Throttle=>o.SubscriptionSeconds;
    public BelExpiryInformation? Contracts=>Enabled?resolver.Resolve(clock.GetUtcNow()):null;
    public BelDerivativesDiagnostics Stats=>new(Interlocked.Read(ref accepted),Interlocked.Read(ref rejected),
        Interlocked.Read(ref lost),queue.Reader.Count,peak,Planned,Interlocked.Read(ref archiveDrops),reason)
        {RejectionCounts=new Dictionary<string,long>(rejectionReasons),LastRejection=lastRejection};
    public DerivativeView? Latest
    {
        get
        {
            lock(tapeGate)
            {
                var v=latest;
                var now=clock.GetUtcNow();
                if(!Enabled || v==null || now<v.DecisionUtc || Contracts is not {} c ||
                    c.MasterAvailableAtUtc>now || seen!=Interlocked.Read(ref epoch)) return null;
                var f=futures.Calculate(c,tape,now);
                var chains=options.Calculate(c,tape,now,monitored);
                return new(now,tape.Fresh(c.Cash,now),f,chains,divergence.Detect(f,chains.FirstOrDefault(),v.Divergence.Context,now));
            }
        }
    }
    public void Disconnect(string why="DISCONNECTED")
    {
        Interlocked.Increment(ref epoch);
        latest=null;reason=why;Planned=0;
    }
    public bool Submit(byte[]? frame,MarketTick? spot,DateTimeOffset received)
    {
        if(!Enabled) return false;
        if(queue.Writer.TryWrite(new(frame,spot,received,Interlocked.Read(ref epoch))))
        {
            peak=Math.Max(peak,queue.Reader.Count);
            return true;
        }
        Interlocked.Increment(ref lost);Disconnect("QUEUE_FULL");return false;
    }
    private void Save(string dataset,DerivativeQuote? q,DateOnly? expiry,object value,string quality,
        string? missing,DateTimeOffset at)
    {
        if(o.EnableArchive && archive.Enabled && !archive.TryAppend(new(null,null,null,null,null,[],at,
            Derivative:new(dataset,q,expiry,value,quality,missing,segment)))) Interlocked.Increment(ref archiveDrops);
    }
    private void Reject(string why,string? token=null,long? exchangeMilliseconds=null,long? sequence=null,DateTimeOffset? received=null)
    {
        reason=why;
        rejectionReasons.AddOrUpdate(why,1,(_,value)=>value+1);
        lastRejection=new(why,token,exchangeMilliseconds,sequence,received??clock.GetUtcNow());
        Interlocked.Increment(ref rejected);
        Save("derivatives_diagnostics",null,null,Stats,"UNAVAILABLE",why,clock.GetUtcNow());
    }
    private DerivativeQuote? Decode(Work w,BelExpiryInformation m)
    {
        if(w.Spot is {} s && s.Symbol=="BEL")
            return new(m.Cash,s.TimestampUtc,w.Received,clock.GetUtcNow(),null,s.Price,null,null,
                null,null,null,null,s.SequenceNumber,"SmartAPI.Quote");
        if(w.Payload is not {Length:379} p) { Reject("INVALID_LENGTH");return null; }
        var token=Encoding.ASCII.GetString(p,2,25).TrimEnd(' ','\0');
        var i=m.Futures.Concat(m.Options).FirstOrDefault(x=>x.InstrumentToken==token);
        if(i==null || (i.OptionType==null?!o.EnableFutures:!o.EnableOptions)) {Reject("INVALID_INSTRUMENT_IDENTITY");return null;}
        if(!parsers.TryGetValue(i,out var parser))
            parsers[i]=parser=new(token,calendar,new(){StaleAfterMilliseconds=o.QuoteSeconds*1000},2);
        var result=parser.Parse(p,w.Received,out var book,out _);
        if(book==null) { Reject(parser.LastRejectionReason??result.ToString(),i.InstrumentToken,
            BinaryPrimitives.ReadInt64LittleEndian(p.AsSpan(35)),BinaryPrimitives.ReadInt64LittleEndian(p.AsSpan(27)),w.Received);return null; }
        long trade=BinaryPrimitives.ReadInt64LittleEndian(p.AsSpan(123));
        long oi=BinaryPrimitives.ReadInt64LittleEndian(p.AsSpan(131));
        DateTimeOffset? last=trade<=0?null:trade<10000000000?DateTimeOffset.FromUnixTimeSeconds(trade):
            DateTimeOffset.FromUnixTimeMilliseconds(trade);
        MarketDepthLevel? bid=book.BidLevels.Count>0?book.BidLevels[0]:null;
        MarketDepthLevel? ask=book.AskLevels.Count>0?book.AskLevels[0]:null;
        return new(i,book.ExchangeTimestampUtc,w.Received,clock.GetUtcNow(),last,book.LastTradedPrice,
            oi<0?null:oi,book.CumulativeTradedVolume,bid?.Price,ask?.Price,bid?.Quantity,ask?.Quantity,
            book.SequenceNumber,book.Source,greeks?.At(i,w.Received));
    }
    private void Process(Work w)
    {
        if(w.Epoch!=Interlocked.Read(ref epoch)) return;
        if(seen!=w.Epoch)
        {
            tape.Restart(w.Received);parsers.Clear();segment=Guid.NewGuid().ToString("N");seen=w.Epoch;
        }
        if(Contracts is not {} m || m.MasterAvailableAtUtc>w.Received) {Reject("MASTER_UNAVAILABLE");return;}
        var before=rejected;
        var q=Decode(w,m);
        if(q==null) {if(rejected==before) Reject("INVALID_PACKET");return;}
        if(tape.Add(q) is {} error) {Reject(tape.RejectionReason??error,q.Instrument.InstrumentToken,
            q.ExchangeTimestampUtc.ToUnixTimeMilliseconds(),q.SequenceNumber,q.ReceivedTimestampUtc);return;}
        var micro=depth?.Enabled==true?depth.CaptureContext():null;
        var at=clock.GetUtcNow();
        var f=futures.Calculate(m,tape,at);
        var chain=options.Calculate(m,tape,at,monitored);
        var d=divergence.Detect(f,chain.FirstOrDefault(),micro,at);
        var v=new DerivativeView(at,tape.Fresh(m.Cash,at),f,chain,d);
        if(w.Epoch!=Interlocked.Read(ref epoch)) return;
        latest=v;
        if(signals!=null && q.Instrument.Exchange=="NFO")
        {
            if(q.Instrument.OptionType==null) signals.FuturesPackets++;else signals.OptionsPackets++;
            if(q.OpenInterest!=null) signals.OiPackets++;
            if(q.Greeks?.ImpliedVolatility!=null) signals.IvPackets++;
        }
        Interlocked.Increment(ref accepted);
        if(!o.EnableArchive || !archive.Enabled) return;
        var quality=tape.Quality(q,at);
        if(q.Instrument.Exchange=="NFO")
            Save(q.Instrument.OptionType==null?"futures_quotes":"option_quotes",q,null,q,
                quality.DataQuality,quality.MissingDataReason,q.AvailableAtUtc);
        var available=clock.GetUtcNow();
        if(f.Current is {} a)
            Save("futures_features",null,a.Quote.Instrument.ExpiryDate,new {at,v.Spot,f,d},
                a.Quality.DataQuality,a.Quality.MissingDataReason,available);
        foreach(var x in chain)
            Save("options_features",null,x.Chain.Expiry,new {at,v.Spot,x},
                x.Chain.FreshLegs==x.Chain.Contracts.Length?"VALID":"PARTIAL",
                x.Chain.FreshLegs==x.Chain.Contracts.Length?null:"MISSING_OR_STALE_LEGS",available);
        Save("derivatives_diagnostics",null,null,Stats,"OBSERVED",reason,available);
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach(var w in queue.Reader.ReadAllAsync(ct))
        {
            try { lock(tapeGate) Process(w); }
            catch(Exception ex) when(ex is not OutOfMemoryException) { Reject("PROCESSING_ERROR"); }
        }
    }
    public override async Task StopAsync(CancellationToken ct)
    {
        queue.Writer.TryComplete();
        if(ExecuteTask!=null) await ExecuteTask.WaitAsync(ct);
        await base.StopAsync(ct);
    }
}
