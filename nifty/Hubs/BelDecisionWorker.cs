using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Hubs;

// Only the ordered Phase 6A worker enqueues. Interactive historical reads never publish.
public sealed class BelDecisionWorker(ObservationProfile profile,IConfiguration config,
    BelSignalDecisionService service,BelMarketDataArchiveService archive,IHubContext<MarketHub> hub):BackgroundService
{
    readonly Channel<(BelFeatureRow Row,string Segment)> queue=Channel.CreateBounded<(BelFeatureRow,string)>(16);
    readonly List<BelFeatureRow> session=[];
    public static readonly string[] FrozenTargets=["VOLATILITY_EXPANSION_range_atr_5","base_5","direction15",
        "FALL_excursion_pct_5","RISE_excursion_pct_5","recovery_5","failure_5","bull_Atr_5","bear_Atr_5"];
    readonly string[] targets=config.GetValue<bool>("Observation:Prospective")?FrozenTargets:config.GetSection("BelV2:Decisions:Targets").Get<string[]>()??
        ["VOLATILITY_EXPANSION_range_atr_5","base_5"];
    long sent, archived, unavailable, lastPublish;
    public object Stats=>new {Enabled,Drops,Pending=queue.Reader.Count,Archived=Interlocked.Read(ref archived),
        Unavailable=Interlocked.Read(ref unavailable),Sent=Interlocked.Read(ref sent),
        LastServerPublishMs=Interlocked.Read(ref sent)>0?(long?)Interlocked.Read(ref lastPublish):null};
    public override async Task StopAsync(CancellationToken ct)
    {
        queue.Writer.TryComplete();
        try { if(ExecuteTask!=null) await ExecuteTask.WaitAsync(ct); }
        finally { await base.StopAsync(ct); }
    }
    long dropped;
    public long Drops=>Interlocked.Read(ref dropped);
    public bool Enabled=>profile.Live && profile.Archive && archive.Enabled && config.GetValue<bool>("BelV2:Decisions:Observe");
    public void Offer(BelFeatureRow row,string segment)
    {
        if(Enabled && !queue.Writer.TryWrite((row,segment))) Interlocked.Increment(ref dropped);
    }
    public static ArchiveInput Packet(BelFeatureRow row,string segment,BelDecision result,DateTimeOffset calculated)=>
        new(null,null,null,null,null,[],calculated,Regime:new("bel_v2_decisions",row.ObservationUtc,calculated,
            row.Quality,row.Source,segment,result,result.AbstentionReason));

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if(!Enabled) return;
        await foreach(var (row,segment) in queue.Reader.ReadAllAsync(ct))
        {
            if(NseCalendar.Date(row.ObservationUtc)!=profile.Day ||
                session.Count>0 && row.ObservationUtc<=session[^1].ObservationUtc) continue;
            session.Add(row);
            var inputs=session.ToArray();
            foreach(var target in targets.Distinct())
            foreach(int label in target=="direction15"?new[]{0,1,2}:new[]{1})
            {
                try
                {
                    var decision=await service.Score(new(target,label),inputs,ct);
                    if(decision.Decision=="UNAVAILABLE") Interlocked.Increment(ref unavailable);
                    if(!archive.TryAppend(Packet(row,segment,decision,DateTimeOffset.UtcNow)))
                        Interlocked.Increment(ref dropped);
                    else Interlocked.Increment(ref archived);
                    if(config.GetValue<bool>("BelV2:Decisions:SignalR"))
                    {
                        await hub.Clients.Group(MarketHub.BelGroup).SendAsync("BelResearchDecision",decision,ct);
                        Interlocked.Exchange(ref lastPublish,(long)(DateTimeOffset.UtcNow-row.ObservationUtc).TotalMilliseconds);
                        Interlocked.Increment(ref sent);
                    }
                }
                catch(Exception) when(!ct.IsCancellationRequested){Interlocked.Increment(ref dropped);}
            }
        }
    }
}
