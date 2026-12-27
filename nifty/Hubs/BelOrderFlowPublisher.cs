using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Hubs;

public sealed class BelOrderFlowPublisher(IOrderFlowReader reader, OrderFlowOptions options,
    IHubContext<MarketHub> hub, TimeProvider clock, ILogger<BelOrderFlowPublisher> logger) : BackgroundService
{
    private DateTimeOffset? _sent;
    private long _lastComparison;
    private OrderFlowClassification? _classification;
    private (string,OrderFlowQuality,long,long,long)? _status;

    public async Task PublishDueAsync(CancellationToken ct)
    {
        if (!options.Enabled || !options.EnableSignalR) return;
        var now=clock.GetUtcNow();
        if ((now-_sent)?.TotalMilliseconds<options.PublishIntervalMilliseconds) return;
        _sent=now;
        var view=reader.ReadFlow();
        var s=view.Status;
        var d=s.Diagnostics;
        var key=(s.CollectorStatus,s.DataQuality,d.Resets,d.DroppedPackets,d.ProcessingErrors);
        var group=hub.Clients.Group(MarketHub.BelGroup);
        if (_status!=key)
        {
            await group.SendAsync("BelOrderFlowStatusChanged",s,ct);
            _status=key;
        }
        if (_classification!=s.Classification)
        {
            await group.SendAsync("BelOrderFlowClassificationChanged",s,ct);
            _classification=s.Classification;
        }
        if (view.Latest!=null && _lastComparison!=d.Comparisons)
        {
            await group.SendAsync("BelOrderFlowUpdated",view,ct);
            _lastComparison=d.Comparisons;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(options.PublishIntervalMilliseconds),clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await PublishDueAsync(stoppingToken); }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            { logger.LogWarning("BEL research order flow publication failed."); }
        }
    }
}
