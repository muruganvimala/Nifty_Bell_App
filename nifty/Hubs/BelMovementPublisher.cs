using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;
using NiftyPrediction.Domain;

namespace NseMcpApi.Hubs;

public sealed class BelMovementPublisher(MovementOptions options,MarketRegimeOptions regime,
    TimeProvider clock,IHubContext<MarketHub> hub,BelMarketDataArchiveService archive,
    BelSuddenFallCalculator fall,BelSuddenRiseCalculator rise,BelRecoveryPublisher? recovery=null,
    BelTrapPublisher? traps=null,BelFeaturePublisher? features=null)
{
    private readonly List<MovementRow> history=[];
    private readonly BelSuddenFallV2Service down=new(fall);
    private readonly BelSuddenRiseV2Service up=new(rise);
    private readonly Dictionary<string,DateTimeOffset> sent=[];
    private long drops;
    public long Drops=>Interlocked.Read(ref drops);
    public bool Enabled=>options.Enabled && options.Live && regime.Enabled && regime.Live;
    public MovementRow[] History(){lock(history) return history.ToArray();}
    public MovementRow? Fresh()
    {
        var row=History().LastOrDefault();
        return row!=null && clock.GetUtcNow()-row.ObservationUtc<=TimeSpan.FromSeconds(regime.FreshSeconds)?row:null;
    }
    public static IEnumerable<ArchiveInput> Packets(MovementRow row,string segment)
    {
        ArchiveInput Packet(string name,object payload)=>new(null,null,null,null,null,[],row.DecisionUtc,
            Regime:new("sudden_movement_"+name,row.ObservationUtc,row.AvailableAtUtc,row.DataQuality,
                row.Source,segment,payload,row.MissingReason));
        yield return Packet("features",row);
        foreach(var signal in new[]{row.Fall,row.Rise}.Where(x=>x.Changed))
            yield return Packet("events",new {row.ObservationUtc,row.DecisionUtc,Signal=signal});
        yield return Packet("diagnostics",new {row.Availability,row.MissingReason,row.DecisionUtc,row.DataQuality});
    }
    public async Task Publish(MovementRow row,CancellationToken ct)
    {
        if(!Enabled || !options.SignalR) return;
        foreach(var s in new[]{row.Fall,row.Rise}.Where(x=>x.Changed))
        {
            string? name=s.EventState switch {
                "WARNING"=>s.Direction=="RISE"?"BelSuddenRiseWarning":"BelSuddenFallWarning",
                "ACTIVE"=>"BelMovementDetected","CONFIRMED"=>"BelMovementConfirmed",
                "RESOLVED" or "INVALIDATED" or "EXPIRED"=>"BelMovementResolved",_=>null};
            if(name==null) continue;
            var key=name+s.Direction;
            if(sent.TryGetValue(key,out var last) && (row.DecisionUtc-last).TotalSeconds<regime.PublishSeconds) continue;
            sent[key]=row.DecisionUtc;
            await hub.Clients.Group(MarketHub.BelGroup).SendAsync(name,new {row.Symbol,row.ObservationUtc,
                row.DecisionUtc,row.ResearchOnly,row.DataQuality,Signal=s},ct);
        }
    }
    public async Task Process(BelMovementService service,BelMarketRegimeResult current,string segment,CancellationToken ct)
    {
        try
        {
            lock(history) if(history.Count>0 && history[^1].ObservationUtc>=current.TimestampUtc) return;
            var row=(await service.History(current.TimestampUtc,ct,current,down,up)).SingleOrDefault();
            if(row==null){Interlocked.Increment(ref drops);return;}
            lock(history)
            {
                history.Add(row);
                if(history.Count>375) history.RemoveAt(0);
            }
            if(recovery!=null) await recovery.Process(row,segment,ct);
            if(traps!=null) await traps.Process(row,segment,ct);
            features?.Process(row,segment,recovery,traps);
            if(options.Archive && archive.Enabled)
                foreach(var p in Packets(row,segment)) if(!archive.TryAppend(p)) Interlocked.Increment(ref drops);
            await Publish(row,ct);
        }
        catch(Exception) when(!ct.IsCancellationRequested){Interlocked.Increment(ref drops);}
    }
}
