using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Hubs;

public sealed class BelDerivativesPublisher(BelDerivativesService service,DerivativeOptions o,
    IHubContext<MarketHub> hub,TimeProvider clock,ILogger<BelDerivativesPublisher> log):BackgroundService
{
    private DateTimeOffset? sent,decision;
    private string? lastState,lastPosition;
    public async Task PublishDueAsync(CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        if(!o.Enabled || !o.EnableSignalR || (now-sent)?.TotalMilliseconds<o.PublishMilliseconds) return;
        sent=now;
        var v=service.Latest;
        var state=v==null?"UNAVAILABLE":"OBSERVED";
        Task Send(string name,object value)=>hub.Clients.Group(MarketHub.BelGroup)
            .SendAsync(name,new {Symbol="BEL",DecisionUtc=v?.DecisionUtc,ResearchOnly=true,Value=value},ct);
        if(state!=lastState) await Send("BelDerivativesStatusChanged",new {state,service.Stats});
        lastState=state;
        if(v==null || v.DecisionUtc==decision) return;
        if(v.Futures.Current is {} f)
        {
            await Send("BelFuturesUpdated",v.Futures);
            if(lastPosition!=f.Positioning.Classification)
                await Send("BelDerivativesPositioningChanged",f.Positioning);
            lastPosition=f.Positioning.Classification;
        }
        if(v.Options.Length>0)
        {
            await Send("BelOptionsChainUpdated",v.Options);
            await Send("BelPCRUpdated",v.Options.Select(x=>new {x.Chain.Expiry,x.Positioning}));
            if(v.Options.Any(x=>x.Volatility.Status=="AVAILABLE"))
                await Send("BelImpliedVolatilityUpdated",v.Options.Select(x=>new {x.Chain.Expiry,x.Volatility}));
        }
        await Send("BelOpenInterestUpdated",new {v.Futures.Current?.References,v.Options});
        if(v.Divergence.Conditions.Length>0) await Send("BelDerivativesDivergenceDetected",v.Divergence);
        decision=v.DecisionUtc;
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(o.PublishMilliseconds));
        while(await timer.WaitForNextTickAsync(ct))
            try {await PublishDueAsync(ct);}
            catch(Exception) when(!ct.IsCancellationRequested) {log.LogWarning("BEL derivatives notification failed.");}
    }
}
