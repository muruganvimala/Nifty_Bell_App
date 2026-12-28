using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class SmartApiLiveCollectorService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISmartApiSessionProvider _sessions;
    private readonly IInstrumentResolver _instruments;
    private readonly IMarketWebSocketConnectionFactory _sockets;
    private readonly IMarketRealtimePublisher _publisher;
    private readonly LiveCandlePersistence _persistence;
    private readonly MarketTickProcessor _tickProcessor;
    private readonly PredictionSchedule _schedule;
    private readonly Channel<MarketCandle> _pendingCandles;
    private readonly SmartApiOptions _options;
    private readonly NseCalendar _calendar;
    private readonly TimeProvider _clock;
    private readonly ILogger<SmartApiLiveCollectorService> _logger;
    private readonly ObservationSignals? signals;
    private readonly object _statusLock = new();
    private string _state = "Starting";
    private DateTimeOffset? _lastOneMinuteUtc;
    private DateTimeOffset? _lastFiveMinuteUtc;
    private DateTimeOffset? _lastGapUtc;
    private int _reconnections;
    private int _processingErrors;
    private bool _missingData;
    private bool _hasConnected;
    private string? _detail;

    public SmartApiLiveCollectorService(IServiceScopeFactory scopeFactory,
        ISmartApiSessionProvider sessions,
        IInstrumentResolver instruments,
        IMarketWebSocketConnectionFactory sockets,
        IMarketRealtimePublisher publisher,
        LiveCandlePersistence persistence,
        PredictionSchedule schedule,
        NseCalendar calendar,
        IOptions<SmartApiOptions> options,
        TimeProvider clock,
        ILogger<SmartApiLiveCollectorService> logger, ObservationSignals? signals=null)
    {
        this.signals=signals;
        _scopeFactory = scopeFactory;
        _schedule = schedule;
        _tickProcessor = new(new OneMinuteAggregator(calendar: calendar), new FiveMinuteAggregator());
        _sessions = sessions;
        _instruments = instruments;
        _sockets = sockets;
        _publisher = publisher;
        _persistence = persistence;
        _options = options.Value;
        _clock = clock;
        _calendar = calendar;
        _logger = logger;
        _pendingCandles = Channel.CreateBounded<MarketCandle>(new BoundedChannelOptions(
            Math.Clamp(_options.LiveCandleChannelCapacity, 32, 50_000))
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.LiveCollectorEnabled)
        {
            SetState("Disabled", "Set SmartApi:LiveCollectorEnabled=true to start live collection.");
            try { await SaveStatusAsync(CancellationToken.None); }
            catch (Exception exception) { _logger.LogWarning("Could not persist disabled collector status ({ExceptionType})", exception.GetType().Name); }
            return;
        }

        using var persistenceCancellation = new CancellationTokenSource();
        var persistenceTask = PersistLoopAsync(persistenceCancellation.Token);
        var finalizerTask = FinalizeLoopAsync(stoppingToken);
        var statusTask = PersistStatusLoopAsync(stoppingToken);
        try
        {
            await ConnectionLoopAsync(stoppingToken);
        }
        finally
        {
            signals?.Nifty.State("STOPPED",_clock.GetUtcNow());
            SetState("Stopping", null);
            try { await Task.WhenAll(finalizerTask, statusTask); }
            catch (OperationCanceledException) { }
            var shutdownUtc = _clock.GetUtcNow();
            var flushed = _tickProcessor.Flush(shutdownUtc);
            foreach (var candle in flushed.FinalizedCandles) EnqueueFinalizedCandle(candle);
            if (flushed.MissingDataDetected)
                MarkGap("Shutdown ended with a missing constituent candle.", shutdownUtc);
            _pendingCandles.Writer.TryComplete();
            try { await SaveStatusAsync(CancellationToken.None); }
            catch (Exception exception) { _logger.LogWarning("Could not persist final collector status ({ExceptionType})", exception.GetType().Name); }
            try { await persistenceTask.WaitAsync(TimeSpan.FromSeconds(30)); }
            catch (TimeoutException)
            {
                persistenceCancellation.Cancel();
                _logger.LogError("Timed out draining finalized candle buffer during shutdown");
                try { await persistenceTask; }
                catch (OperationCanceledException) { }
            }
            catch (OperationCanceledException) { }
            SetState("Stopped", null);
            try { await SaveStatusAsync(CancellationToken.None); }
            catch (Exception exception) { _logger.LogWarning("Could not persist stopped collector status ({ExceptionType})", exception.GetType().Name); }
        }
    }

    private async Task ConnectionLoopAsync(CancellationToken cancellationToken)
    {
        var delaySeconds = 1;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var now=_clock.GetUtcNow();
                var sessionDate=NseCalendar.Date(now);
                if(!_calendar.IsTradingDay(sessionDate) || now<NseCalendar.Open(sessionDate)
                    || now>=NseCalendar.Close(sessionDate,"NIFTY") || signals?.InWindow(now)==false)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5),_clock,cancellationToken);
                    continue;
                }
                signals?.Nifty.State("AUTHENTICATING",_clock.GetUtcNow());
                SetState("Connecting", null);
                var session = await _sessions.GetValidSessionAsync(cancellationToken);
                var instrument = await _instruments.ResolveAsync("NIFTY", cancellationToken);
                await using var socket = _sockets.Create(session, _options.ClientCode, _options.ApiKey);
                await socket.ConnectAsync(cancellationToken);
                await socket.SendTextAsync(SmartApiWebSocketProtocol.BuildNiftyLtpSubscription(instrument.Token), cancellationToken);
                signals?.Nifty.State("CONNECTED",_clock.GetUtcNow());
                SetState("Connected", null);
                lock (_statusLock) _hasConnected = true;
                delaySeconds = 1;
                using var connectionCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                {
                    var remaining=NseCalendar.Close(sessionDate,"NIFTY").AddSeconds(5)-_clock.GetUtcNow();
                    connectionCancellation.CancelAfter(remaining>TimeSpan.Zero?remaining:TimeSpan.Zero);
                }
                var lastPongTicks = _clock.GetUtcNow().UtcTicks;
                var receiveTask = ReceiveLoopAsync(socket, instrument.Token,
                    value => Interlocked.Exchange(ref lastPongTicks, value.UtcTicks), connectionCancellation.Token);
                var heartbeatTask = HeartbeatLoopAsync(socket,
                    () => new DateTimeOffset(Interlocked.Read(ref lastPongTicks), TimeSpan.Zero), connectionCancellation.Token);
                var completed = await Task.WhenAny(receiveTask, heartbeatTask);
                connectionCancellation.Cancel();
                try { await completed; }
                finally
                {
                    try { await Task.WhenAll(receiveTask, heartbeatTask); }
                    catch (OperationCanceledException) { }
                }
                if (!cancellationToken.IsCancellationRequested)
                    throw new WebSocketException("SmartAPI WebSocket task ended unexpectedly.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { break; }
            catch (OperationCanceledException) when (_clock.GetUtcNow()>=NseCalendar.Close(NseCalendar.Date(_clock.GetUtcNow()),"NIFTY"))
            { signals?.Nifty.State("CLOSED",_clock.GetUtcNow()); }
            catch (Exception exception)
            {
                signals?.Nifty.State("RECONNECTING",_clock.GetUtcNow());
                var hadConnection = false;
                lock (_statusLock)
                {
                    hadConnection = _hasConnected;
                    if (hadConnection) _reconnections++;
                    _processingErrors++;
                    _state = "Reconnecting";
                    _detail = $"Connection failed ({exception.GetType().Name}).";
                }
                if (hadConnection) MarkGap("Live WebSocket disconnected; market data may be missing during reconnect.", _clock.GetUtcNow());
                _logger.LogWarning("SmartAPI live connection failed ({ExceptionType}); retrying in {DelaySeconds}s",
                    exception.GetType().Name, delaySeconds);
                var wait = Math.Clamp(delaySeconds, 1, Math.Clamp(_options.ReconnectMaximumDelaySeconds, 1, 300));
                try { await Task.Delay(TimeSpan.FromSeconds(wait), _clock, cancellationToken); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { break; }
                delaySeconds = ReconnectBackoffPolicy.NextDelaySeconds(delaySeconds, _options.ReconnectMaximumDelaySeconds);
            }
        }
    }

    private async Task ReceiveLoopAsync(IMarketWebSocketConnection socket, string token,
        Action<DateTimeOffset> onPong, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var frame = await socket.ReceiveAsync(cancellationToken);
            if (frame.Type == MarketWebSocketFrameType.Close)
                throw new WebSocketException("SmartAPI closed the WebSocket.");
            if (frame.Type == MarketWebSocketFrameType.Text)
            {
                var text = Encoding.UTF8.GetString(frame.Payload);
                if (string.Equals(text, "pong", StringComparison.OrdinalIgnoreCase))
                {
                    onPong(_clock.GetUtcNow());
                    continue;
                }
                _logger.LogDebug("Received SmartAPI WebSocket control text (length {Length})", text.Length);
                continue;
            }
            try
            {
                var tick = SmartApiBinaryTickParser.Parse(frame.Payload, token);
                if (tick is null) continue;
                var result = _tickProcessor.Process(tick, _clock.GetUtcNow());
                if(result.Tick.Accepted) signals?.Nifty.Tick(tick.TimestampUtc);
                if (result.Tick.Error is not null)
                {
                    lock (_statusLock) _processingErrors++;
                    _logger.LogWarning("Rejected SmartAPI market tick ({Reason})", result.Tick.Error);
                }
                if (result.Tick.OutOfOrder && !result.Tick.Accepted)
                    MarkGap("Late market tick arrived after candle finalization.", tick.TimestampUtc);
                foreach (var candle in result.FinalizedCandles) EnqueueFinalizedCandle(candle);
            }
            catch (InvalidDataException exception)
            {
                lock (_statusLock) _processingErrors++;
                MarkGap("Invalid SmartAPI market packet.", _clock.GetUtcNow());
                _logger.LogWarning("Rejected malformed SmartAPI market packet ({ExceptionType})", exception.GetType().Name);
            }
        }
    }

    private async Task HeartbeatLoopAsync(IMarketWebSocketConnection socket,
        Func<DateTimeOffset> getLastPongUtc, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), _clock);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            if (_clock.GetUtcNow() - getLastPongUtc() > TimeSpan.FromSeconds(65))
                throw new WebSocketException("SmartAPI heartbeat timed out.");
            await socket.SendTextAsync("ping", cancellationToken);
        }
    }

    private async Task FinalizeLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _clock);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var now = _clock.GetUtcNow();
            var result = _tickProcessor.FinalizeDue(now);
            foreach (var candle in result.FinalizedCandles) EnqueueFinalizedCandle(candle);
            if (result.MissingDataDetected)
                MarkGap("One or more market intervals had missing data.", _tickProcessor.LastGapUtc ?? now);
        }
    }

    private void EnqueueFinalizedCandle(MarketCandle candle)
    {
        lock (_statusLock)
        {
            if (candle.Interval == CandleInterval.OneMinute) _lastOneMinuteUtc = candle.EndTimeUtc;
            else _lastFiveMinuteUtc = candle.EndTimeUtc;
        }
        EnqueueCandle(candle);
    }

    private void EnqueueCandle(MarketCandle candle)
    {
        if (_pendingCandles.Writer.TryWrite(candle)) return;
        signals?.Nifty.Drop();
        lock (_statusLock)
        {
            _processingErrors++;
            _missingData = true;
            _lastGapUtc = candle.StartUtc;
            _detail = "Finalized candle buffer is full; at least one candle could not be queued.";
        }
        _logger.LogError("Finalized candle buffer is full; dropped interval {Interval} at {StartUtc}", candle.Interval, candle.StartUtc);
    }

    private async Task PersistLoopAsync(CancellationToken cancellationToken)
    {
        var batch = new List<MarketCandle>(100);
        await foreach (var candle in _pendingCandles.Reader.ReadAllAsync(cancellationToken))
        {
            batch.Add(candle);
            while (batch.Count < 100 && _pendingCandles.Reader.TryRead(out var next)) batch.Add(next);
            var delaySeconds = 1;
            while (true)
            {
                try
                {
                    await _persistence.PersistWithRetryAsync(batch, async (candles, token) =>
                    {
                        await using var scope = _scopeFactory.CreateAsyncScope();
                        var repository = scope.ServiceProvider.GetRequiredService<IMarketCandleRepository>();
                        await repository.UpsertAsync(candles, token);
                    }, cancellationToken);
                    foreach (var saved in batch)
                    {
                        _schedule.TrySchedule(saved);
                        try { await _publisher.PublishCandleAsync(saved, cancellationToken); }
                        catch (Exception exception) when (exception is not OperationCanceledException)
                        {
                            lock (_statusLock) _processingErrors++;
                            _logger.LogWarning("Could not publish persisted candle to SignalR ({ExceptionType})", exception.GetType().Name);
                        }
                    }
                    batch.Clear();
                    break;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    lock (_statusLock)
                    {
                        _processingErrors++;
                        _detail = $"Candle persistence failed ({exception.GetType().Name}); retrying buffered batch.";
                    }
                    _logger.LogError("Could not handle finalized candle batch ({ExceptionType}); retaining batch and retrying",
                        exception.GetType().Name);
                    await Task.Delay(TimeSpan.FromSeconds(delaySeconds), _clock, cancellationToken);
                    delaySeconds = Math.Min(delaySeconds * 2, 30);
                }
            }
        }
    }

    private async Task PersistStatusLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5), _clock);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            try { await SaveStatusAsync(cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                lock (_statusLock) _processingErrors++;
                _logger.LogWarning("Could not update live collector status ({ExceptionType})", exception.GetType().Name);
            }
        }
    }

    private async Task SaveStatusAsync(CancellationToken cancellationToken)
    {
        var status = SnapshotStatus();
        await using var scope = _scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ILiveCollectorStatusStore>();
        await store.SetLiveAsync(status, cancellationToken);
        await _publisher.PublishStatusAsync(status, cancellationToken);
    }

    private LiveCollectorStatusDto SnapshotStatus()
    {
        lock (_statusLock)
            return new LiveCollectorStatusDto(_state, "NIFTY", _tickProcessor.LastAcceptedTickUtc, _lastOneMinuteUtc,
                _lastFiveMinuteUtc, _reconnections, _processingErrors,
                _missingData || _tickProcessor.MissingMinuteCount > 0,
                _lastGapUtc ?? _tickProcessor.LastGapUtc, _detail);
    }

    private void SetState(string state, string? detail)
    {
        lock (_statusLock) { _state = state; _detail = detail; }
    }

    private void MarkGap(string detail, DateTimeOffset atUtc)
    {
        lock (_statusLock) { _missingData = true; _lastGapUtc = atUtc; _detail = detail; }
    }

}
