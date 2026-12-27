using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Hubs;

public sealed class BelLiquidityPublisher(ILiquidityReader reader,LiquidityOptions options,
    IHubContext<MarketHub> hub,TimeProvider clock,ILogger<BelLiquidityPublisher> logger) : BackgroundService
{
    private DateTimeOffset? _sent;
    private (string,LiquidityQuality,long,long,long)? _state;
    private LiquidityClassification? _classification;
    private long _processed;
    private HashSet<Guid> _active=[],_closed=[];

    public async Task PublishDueAsync(CancellationToken ct)
    {
        if (!options.Enabled || !options.EnableSignalR) return;
        var now=clock.GetUtcNow();
        if ((now-_sent)?.TotalMilliseconds<options.PublishIntervalMilliseconds) return;
        _sent=now;
        var view=reader.ReadLiquidity();
        var s=view.Status;
        var d=s.Diagnostics;
        var key=(s.CollectorStatus,s.DataQuality,d.Discontinuities,d.QueueDrops,d.ProcessingErrors);
        var group=hub.Clients.Group(MarketHub.BelGroup);
        if (_state!=key)
        {
            await group.SendAsync("BelLiquidityStatusChanged",s,ct);
            _state=key;
        }
        if (_classification!=view.Latest?.Classification)
        {
            await group.SendAsync("BelLiquidityChanged",view with {History=[]},ct);
            _classification=view.Latest?.Classification;
        }
        foreach(var e in view.ActiveEvents.Where(e=>!_active.Contains(e.Id)))
        {
            string? name=e.EventType switch
            {
                "VACUUM"=>"BelLiquidityVacuumDetected",
                "BID_REPLENISHED" or "ASK_REPLENISHED"=>"BelLiquidityReplenished",
                "BUY_ABSORPTION" or "SELL_ABSORPTION"=>"BelAbsorptionDetected",
                _=>null
            };
            if(name!=null) await group.SendAsync(name,e,ct);
        }
        foreach(var e in view.History.Where(e=>!_closed.Contains(e.Id)))
            await group.SendAsync("BelLiquidityEventResolved",e,ct);
        _active=view.ActiveEvents.Select(e=>e.Id).ToHashSet();
        _closed=view.History.Select(e=>e.Id).ToHashSet();
        if (view.Latest!=null && _processed!=d.Processed)
        {
            await group.SendAsync("BelLiquidityUpdated",view with { History=[] },ct);
            _processed=d.Processed;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(options.PublishIntervalMilliseconds),clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await PublishDueAsync(stoppingToken); }
            catch(Exception) when(!stoppingToken.IsCancellationRequested)
            { logger.LogWarning("BEL research liquidity publication failed."); }
        }
    }
}
