using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;
using NiftyPrediction.Domain;

namespace NseMcpApi.Hubs;

// Invoked by the existing ordered movement worker, never by the socket receive loop.
public sealed class BelRecoveryPublisher(RecoveryOptions o,MarketRegimeOptions regimes,
    BelBaseFormationService bases,TimeProvider clock,IHubContext<MarketHub> hub,BelMarketDataArchiveService archive)
{
    private readonly BelRecoveryDetectionService detector=new(o,bases,regimes);
    private readonly List<RecoveryRow> rows=[];
    private long drops;
    public long Drops=>Interlocked.Read(ref drops);
    public RecoveryRow[] History(){lock(rows) return rows.ToArray();}
    public RecoveryRow? Fresh()
    {
        var last=History().LastOrDefault();
        return last!=null && clock.GetUtcNow()-last.ObservationUtc<=TimeSpan.FromSeconds(regimes.FreshSeconds)?last:null;
    }
    public static IEnumerable<ArchiveInput> Packets(RecoveryRow row,string segment)
    {
        ArchiveInput Packet(string name)=>new(null,null,null,null,null,[],row.DecisionUtc,
            Regime:new("recovery_"+name,row.ObservationUtc,row.AvailableAtUtc,row.DataQuality,
                row.Source,segment,row,row.MissingReason));
        yield return Packet("features");
        if(row.Changed || row.BaseChanged) yield return Packet("events");
    }
    public async Task Process(MovementRow input,string segment,CancellationToken ct)
    {
        if(!o.Enabled || !o.Live) return;
        try
        {
            RecoveryRow row;
            lock(rows)
            {
                if(rows.Count>0 && input.ObservationUtc<=rows[^1].ObservationUtc)return;
                row=detector.Observe(input,clock.GetUtcNow());
                rows.Add(row);
                if(rows.Count>375) rows.RemoveAt(0);
            }
            if(o.Archive && archive.Enabled)
                foreach(var packet in Packets(row,segment)) if(!archive.TryAppend(packet)) Interlocked.Increment(ref drops);
            if(!o.SignalR) return;
            var group=hub.Clients.Group(MarketHub.BelGroup);
            if(row.Changed) await group.SendAsync("BelRecoveryChanged",row,ct);
            if(row.BaseChanged) await group.SendAsync("BelBaseFormationChanged",row,ct);
        }
        catch(Exception) when(!ct.IsCancellationRequested){Interlocked.Increment(ref drops);}
    }
}
