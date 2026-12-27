using Microsoft.AspNetCore.SignalR;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NseMcpApi.Hubs;

public sealed class MarketHub : Hub
{
    private static int connections;
    public static int Connections=>Volatile.Read(ref connections);
    public override Task OnConnectedAsync()
    {
        Interlocked.Increment(ref connections);
        return base.OnConnectedAsync();
    }
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        Interlocked.Decrement(ref connections);
        return base.OnDisconnectedAsync(exception);
    }

    public const string BelGroup = "market:BEL";
    public Task SubscribeBel() => Groups.AddToGroupAsync(Context.ConnectionId, BelGroup);
    public Task UnsubscribeBel() => Groups.RemoveFromGroupAsync(Context.ConnectionId, BelGroup);

    public const string NiftyGroup = "market:NIFTY";

    public Task SubscribeNifty() => Groups.AddToGroupAsync(Context.ConnectionId, NiftyGroup);
    public Task UnsubscribeNifty() => Groups.RemoveFromGroupAsync(Context.ConnectionId, NiftyGroup);
}

public sealed class SignalRMarketRealtimePublisher(IHubContext<MarketHub> hub) : IMarketRealtimePublisher, IPredictionPublisher, IBelPublisher, IBelPressurePublisher, IBelWarningPublisher, IBelPaperPublisher
{
    public Task PublishPaperAsync(BelPaperSignal signal, bool created, CancellationToken ct) =>
        hub.Clients.Group(MarketHub.BelGroup).SendAsync(created ? "BelPaperSignalCreated" : "BelPaperSignalEvaluated", signal, ct);

    public Task PublishWarningAsync(BelEarlyWarning warning, CancellationToken ct) =>
        hub.Clients.Group(MarketHub.BelGroup).SendAsync("BelEarlyWarningUpdated", warning, ct);

    public Task PublishPressureAsync(BelPressureDto pressure, CancellationToken ct) =>
        hub.Clients.Group(MarketHub.BelGroup).SendAsync("BelPressureUpdated", pressure, ct);

    public Task PublishAsync(BelCompleted completed, CancellationToken token) =>
        hub.Clients.Group(MarketHub.BelGroup).SendAsync("PredictionCompleted", completed, token);

    public Task PublishAsync(PredictionHistory prediction, CancellationToken token) =>
        hub.Clients.Group(MarketHub.NiftyGroup).SendAsync("PredictionCompleted", prediction, token);

    public Task PublishCandleAsync(MarketCandle candle, CancellationToken cancellationToken) =>
        hub.Clients.Group(candle.Symbol == "BEL" ? MarketHub.BelGroup : MarketHub.NiftyGroup).SendAsync("CandleFinalized", new
        {
            symbol = candle.Symbol,
            interval = candle.Interval == CandleInterval.OneMinute ? "1m" : "5m",
            startTimeUtc = candle.StartUtc,
            endTimeUtc = candle.EndTimeUtc,
            candle.Open,
            candle.High,
            candle.Low,
            candle.Close,
            candle.Volume,
            candle.IsFinal,
            candle.DataQuality,
            candle.ObservedTickCount
        }, cancellationToken);

    public Task PublishStatusAsync(LiveCollectorStatusDto status, CancellationToken cancellationToken) =>
        hub.Clients.Group(MarketHub.NiftyGroup).SendAsync("CollectorStatusChanged", status, cancellationToken);
}
