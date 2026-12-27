using Microsoft.AspNetCore.SignalR;
using System.Threading.Channels;
using NiftyPrediction.Infrastructure;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Hubs;

public sealed class BelRegimePublisher(MarketRegimeOptions o,TimeProvider clock,IServiceScopeFactory scopes,
    IHubContext<MarketHub> hub,BelMarketDepthService depth,BelDerivativesService nfo,
    BelMarketDataArchiveService archive,ObservationSignals signals,BelMovementPublisher? movements=null):BackgroundService
{
    private readonly Channel<DateTimeOffset> queue=Channel.CreateBounded<DateTimeOffset>(8);
    private readonly List<BelMarketRegimeResult> history=[];
    private readonly BelRegimeTransitionService observed=new(o);
    public BelMarketRegimeResult? Fresh()
    {
        var row=History().LastOrDefault();
        var now=clock.GetUtcNow();
        return row!=null && row.AvailableAtUtc<=now && now-row.TimestampUtc<=TimeSpan.FromSeconds(60+o.FreshSeconds)?row:null;
    }
    private readonly string segment=Guid.NewGuid().ToString("N");
    private DateTimeOffset? lastSent;
    private RegimeState? lastState;
    private long dropped;
    public long Drops=>Interlocked.Read(ref dropped);
    public string State {get;private set;}="DISABLED";
    public BelMarketRegimeResult[] History(){lock(history) return history.ToArray();}
    private void Enqueue(DateTimeOffset end)
    {
        if(!queue.Writer.TryWrite(end)) Interlocked.Increment(ref dropped);
    }
    public async Task PublishAsync(BelMarketRegimeResult r,CancellationToken ct)
    {
        if(!o.Enabled || !o.Live || !o.SignalR || (clock.GetUtcNow()-lastSent)?.TotalSeconds<o.PublishSeconds) return;
        lastSent=clock.GetUtcNow();
        var client=hub.Clients.Group(MarketHub.BelGroup);
        if(lastState!=r.Regime) await client.SendAsync("BelRegimeChanged",r,ct);
        if(r.Transitions.Length>0) await client.SendAsync("BelRegimeTransitionDetected",r.Transitions,ct);
        if(State!=r.DataQuality) await client.SendAsync("BelRegimeStatusChanged",new {r.TimestampUtc,r.DataQuality,r.Availability},ct);
        lastState=r.Regime;
    }
    public static IEnumerable<ArchiveInput> Packets(BelMarketRegimeResult row,string segment)
    {
        ArchiveInput Packet(string dataset,object payload)=>new(null,null,null,null,null,[],row.AvailableAtUtc,
            Regime:new(dataset,row.TimestampUtc,row.ReceivedUtc,row.DataQuality,row.Source,segment,payload,row.MissingReason));
        yield return Packet("market_regime_features",row);
        foreach(var change in row.Transitions) yield return Packet("market_regime_transitions",change);
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        signals.BelMinute+=Enqueue;
        State="WAITING";
        try
        {
            await foreach(var end in queue.Reader.ReadAllAsync(ct))
            {
                try
                {
                    using var scope=scopes.CreateScope();
                    var service=scope.ServiceProvider.GetRequiredService<BelMarketRegimeService>();
                    var row=(await service.History(end,ct,true)).LastOrDefault();
                    if(row==null || row.TimestampUtc!=end) { State="UNKNOWN";continue; }
                    var micro=depth.Enabled?depth.CaptureContext(movements?.Enabled==true):null;
                    var derivatives=nfo.Latest;
                    var received=clock.GetUtcNow();
                    var current=service.Attach(row,micro,derivatives,received,clock.GetUtcNow());
                    // A live transition needs observations actually seen by this instance.
                    // Never confirm using reconstructed decisions from earlier in the day.
                    var transition=observed.Observe(end,current.Candidate,current.Supporting);
                    current=current with {Regime=transition.State,
                        Transitions=transition.Changes.Select(x=>x with {ConfirmedUtc=current.AvailableAtUtc}).ToArray()};
                    lock(history)
                    {
                        if(history.Count>0 && history[^1].TimestampUtc>=end) continue;
                        history.Add(current);
                        if(history.Count>375) history.RemoveAt(0);
                    }
                    if(o.Archive && archive.Enabled)
                        foreach(var input in Packets(current,segment))
                            if(!archive.TryAppend(input)) Interlocked.Increment(ref dropped);
                    if(movements?.Enabled==true)
                        await movements.Process(scope.ServiceProvider.GetRequiredService<BelMovementService>(),current,segment,ct);
                    await PublishAsync(current,ct);
                    State=current.DataQuality;
                }
                catch(Exception) when(!ct.IsCancellationRequested){State="UNAVAILABLE";Interlocked.Increment(ref dropped);}
            }
        }
        finally {signals.BelMinute-=Enqueue;}
    }
}
