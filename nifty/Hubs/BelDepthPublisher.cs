using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;

namespace NseMcpApi.Hubs;

// Sampling on a separate timer keeps hub latency out of both the socket and depth readers.
public sealed class BelDepthPublisher(IBelMarketDepthService depth, MarketDepthOptions options,
    IHubContext<MarketHub> hub, TimeProvider clock, ILogger<BelDepthPublisher> logger) : BackgroundService
{
    private DateTimeOffset? _sent;
    private (DateTimeOffset Time,long? Sequence)? _lastBook;
    private (string State,string Quality,long Gaps,long Lost,long Errors)? _lastStatus;

    public async Task PublishDueAsync(CancellationToken ct)
    {
        if(!depth.Enabled || !options.EnableSignalR) return;
        var now=clock.GetUtcNow();
        if(_sent.HasValue && (now-_sent.Value).TotalMilliseconds<options.PublishIntervalMilliseconds) return;
        _sent=now;
        var view=depth.Read(false);
        var state=view.Status;
        var statusKey=(state.CollectorStatus,state.DataQuality.ToString(),state.Gaps,state.Dropped,state.ProcessingErrors);
        var group=hub.Clients.Group(MarketHub.BelGroup);
        if(_lastStatus!=statusKey)
        {
            await group.SendAsync("BelDepthStatusChanged",state,ct);
            _lastStatus=statusKey;
        }
        if(view.Snapshot is not {} book) { _lastBook=null; return; }
        var key=(book.ReceivedTimestampUtc,book.SequenceNumber);
        if(_lastBook==key) return;
        await group.SendAsync("BelDepthUpdated",book,ct);
        await group.SendAsync("BelOrderBookImbalanceUpdated",new {
            book.Symbol,book.ExchangeTimestampUtc,book.ReceivedTimestampUtc,book.SequenceNumber,
            book.DataQuality,view.Imbalance,state.ResearchOnly
        },ct);
        _lastBook=key;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!depth.Enabled || !options.EnableSignalR) return;
        using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(options.PublishIntervalMilliseconds),clock);
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await PublishDueAsync(stoppingToken); }
            catch(Exception) when(!stoppingToken.IsCancellationRequested)
            { logger.LogWarning("BEL research depth publication failed."); }
        }
    }
}
