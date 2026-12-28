using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;
using NiftyPrediction.Domain;

namespace NseMcpApi.Hubs;

// Invoked by the existing ordered movement worker, never by the socket receive loop.
public sealed class BelTrapPublisher(TrapOptions o,MarketRegimeOptions regimes,
    TimeProvider clock,IHubContext<MarketHub> hub,BelMarketDataArchiveService archive)
{
    private readonly BelBreakoutTrapService detector=new(o,regimes);
    private readonly List<TrapRow> rows=[];
    private long drops;
    public long Drops=>Interlocked.Read(ref drops);
    public TrapRow[] History(){lock(rows) return rows.ToArray();}
    public TrapRow? Fresh()
    {
        var last=History().LastOrDefault();
        return last!=null && clock.GetUtcNow()-last.ObservationUtc<=TimeSpan.FromSeconds(regimes.FreshSeconds)?last:null;
    }
    public static IEnumerable<ArchiveInput> Packets(TrapRow row,string segment)
    {
        ArchiveInput Packet(string name)=>new(null,null,null,null,null,[],row.DecisionUtc,
            Regime:new("breakout_trap_"+name,row.ObservationUtc,row.AvailableAtUtc,row.DataQuality,
                row.Source,segment,row,row.MissingReason));
        yield return Packet("features");
        if(row.Events.Any(x=>x.Changed)) yield return Packet("events");
    }
    public async Task Process(MovementRow input,string segment,CancellationToken ct)
    {
        if(!o.Enabled || !o.Live) return;
        try
        {
            TrapRow row;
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
            foreach(var e in row.Events.Where(x=>x.Changed))
            {
                var payload=new {row.Symbol,row.DecisionUtc,row.ResearchOnly,row.DataQuality,Event=e};
                if(e.WarningUtc==row.DecisionUtc) await group.SendAsync("BelTrapRisk",payload,ct);
                if(e.ConfirmationUtc==row.DecisionUtc)
                    await group.SendAsync(e.State.StartsWith("GENUINE")?"BelBreakoutConfirmed":"BelTrapConfirmed",payload,ct);
            }
        }
        catch(Exception) when(!ct.IsCancellationRequested){Interlocked.Increment(ref drops);}
    }
}
