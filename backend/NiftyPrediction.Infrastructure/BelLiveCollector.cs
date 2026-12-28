using System.Buffers.Binary;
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

// One decoder per subscription. Only the equity has a meaningful traded quantity.
public sealed class BelQuoteDecoder(IReadOnlyDictionary<string,string> symbols, DateTimeOffset subscribed)
{
    private readonly Dictionary<string,(DateTimeOffset Time,long Seq,long Total)> _previous = new();

    public MarketTick? Decode(ReadOnlySpan<byte> frame, DateTimeOffset now)
    {
        if (frame.Length < 75 || frame[0] != 2 || frame[1] != 1) return null;
        var token = Encoding.ASCII.GetString(frame[2..27]).TrimEnd('\0',' ');
        if (!symbols.TryGetValue(token, out var symbol)) return null;
        var seq = BinaryPrimitives.ReadInt64LittleEndian(frame[27..]);
        var ms = BinaryPrimitives.ReadInt64LittleEndian(frame[35..]);
        var price = BinaryPrimitives.ReadInt64LittleEndian(frame[43..]);
        var total = BinaryPrimitives.ReadInt64LittleEndian(frame[67..]);
        if (price <= 0 || ms <= 0 || ms > now.ToUnixTimeMilliseconds() || (symbol == "BEL" && total < 0)) return null;
        var time = DateTimeOffset.FromUnixTimeMilliseconds(ms);
        var open = NseCalendar.Open(NseCalendar.Date(now));
        if (time < open || time >= NseCalendar.Close(NseCalendar.Date(now),symbol)) return null;
        decimal? delta = null;
        if (_previous.TryGetValue(token, out var prev) && prev.Time >= open)
        {
            if (time < prev.Time || (time == prev.Time && seq <= prev.Seq)) return null;
            if (symbol == "BEL" && total >= prev.Total && ms/60000 - prev.Time.ToUnixTimeMilliseconds()/60000 <= 1)
                delta = total - prev.Total;
        }
        else if (symbol == "BEL" && subscribed <= open && time < open.AddMinutes(1))
            delta = total;
        _previous[token] = (time,seq,total);
        return new MarketTick(symbol, time, price/100m, delta, $"{token}:{ms}:{seq}", seq);
    }
}

public sealed class BelLiveCollector(BelUniverse master, ISmartApiSessionProvider sessions,
    IMarketWebSocketConnectionFactory factory, IOptions<SmartApiOptions> options, NseCalendar calendar,
    IServiceScopeFactory scopes, ILogger<BelLiveCollector> log, IBelMarketDepthService depth,
    BelDerivativesService? derivatives=null,DerivativeOptions? settings=null,
    BelObservationSchedule? schedule=null,ObservationSignals? signals=null) : BackgroundService
{
    private readonly Channel<MarketCandle> _queue = Channel.CreateBounded<MarketCandle>(1024);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var persistence=new CancellationTokenSource();
        var save = PersistAsync(persistence.Token);
        int pause=1;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var now = DateTimeOffset.UtcNow;
                var day = NseCalendar.Date(now);
                var open = NseCalendar.Open(day);
                var close=NseCalendar.FeedClose(day,derivatives?.Enabled==true);
                if ((signals?.Session==null || signals.Session==day && now>=open) && calendar.IsTradingDay(day) && now >= open.AddMinutes(-2) && now < close)
                {
                    try { signals?.Bel.State("AUTHENTICATING",now);await StreamAsync(close.AddSeconds(5), ct);pause=1; }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    { pause=Math.Min(60,pause*2); log.LogWarning("BEL stream interrupted ({Type}). Check session gaps.", ex.GetType().Name); }
                    finally { signals?.Bel.State("DISCONNECTED",DateTimeOffset.UtcNow); if (depth.Enabled) depth.Disconnected(); derivatives?.Disconnect(); }
                }
                await Task.Delay(TimeSpan.FromSeconds(now<open.AddMinutes(-2)?15:pause), ct);
            }
        }
        finally
        {
            _queue.Writer.TryComplete();
            persistence.CancelAfter(TimeSpan.FromSeconds(30));
            try { await save; }
            catch(OperationCanceledException) { signals?.Bel.Drop(); }
        }
    }

    private async Task StreamAsync(DateTimeOffset end, CancellationToken stop)
    {
        var cfg = options.Value;
        var symbols = (await master.ResolveAsync(stop))
            .Where(x => x.Symbol != "NIFTY" || !cfg.LiveCollectorEnabled)
            .ToDictionary(x => x.Token, x => x.Symbol);
        var processors = symbols.Values.ToDictionary(s => s,
            s => new MarketTickProcessor(new OneMinuteAggregator(calendar:calendar, symbol:s),new FiveMinuteAggregator()));
        var session = await sessions.GetValidSessionAsync(stop);
        await using var socket = factory.Create(session, cfg.ClientCode, cfg.ApiKey);
        await socket.ConnectAsync(stop);
        await socket.SendTextAsync(JsonSerializer.Serialize(new {
            correlationID = Guid.NewGuid().ToString("N")[..10], action = 1,
            @params = new { mode = 2, tokenList = new[] { new { exchangeType = 1, tokens = symbols.Keys.ToArray() } } }
        }), stop);
        // Quote remains authoritative for candle price and volume, including during a depth outage.
        string? depthId=null;
        if(depth.Enabled)
        {
            var token=symbols.Single(x=>x.Value=="BEL").Key;
            depthId=Guid.NewGuid().ToString("N")[..10];
            await socket.SendTextAsync(SmartApiWebSocketProtocol.BuildBelDepthSubscription(token,depthId),stop);
            depth.Connected(token);
        }
        var research=derivatives?.Enabled==true?derivatives:null;
        var plan=research!=null && settings!=null?new DerivativeSubscriptions(settings):null;
        var rejected=false;
        signals?.Bel.State("CONNECTED",DateTimeOffset.UtcNow);
        long lastFrame=Environment.TickCount64;
        var decoder = new BelQuoteDecoder(symbols, DateTimeOffset.UtcNow);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var ct = linked.Token;
        void Queue(MarketTickProcessorResult result)
        {
            if (result.MissingDataDetected) log.LogWarning("BEL stream has incomplete coverage.");
            foreach (var bar in result.FinalizedCandles)
                if ((bar.Symbol == "BEL" || bar.Interval == CandleInterval.FiveMinutes) && !_queue.Writer.TryWrite(bar))
                    { signals?.Bel.Drop();log.LogError("BEL persistence queue full. Missing {Symbol} at {Start}", bar.Symbol, bar.StartUtc); }
        }
        async Task Receive()
        {
            while (!ct.IsCancellationRequested)
            {
                var frame = await socket.ReceiveAsync(ct);
                Interlocked.Exchange(ref lastFrame,Environment.TickCount64);
                if (frame.Type == MarketWebSocketFrameType.Close) return;
                if (frame.Type == MarketWebSocketFrameType.Text)
                {
                    var message=Encoding.UTF8.GetString(frame.Payload);
                    if (message.Contains("error", StringComparison.OrdinalIgnoreCase))
                    {
                        if(research!=null && message.Contains("d6",StringComparison.Ordinal))
                        {
                            Volatile.Write(ref rejected,true);
                            research.Disconnect("SUBSCRIPTION_REJECTED");
                            continue;
                        }
                        if(depthId!=null && message.Contains(depthId,StringComparison.Ordinal))
                        {
                            depth.Disconnected();
                            log.LogWarning("BEL depth subscription rejected. Quote collection continues.");
                            continue;
                        }
                        throw new InvalidDataException("Quote subscription rejected.");
                    }
                    continue;
                }
                var now = DateTimeOffset.UtcNow;
                if(frame.Payload.Length>1 && frame.Payload[1]==2)
                {
                    if(!Volatile.Read(ref rejected)) research?.Submit(frame.Payload,null,now);
                    continue;
                }
                if(depth.Enabled && frame.Payload.Length>0 && frame.Payload[0]==SmartApiMarketDepthParser.Mode)
                {
                    depth.TrySubmit(frame.Payload,now);
                    continue;
                }
                if (decoder.Decode(frame.Payload, now) is { } tick)
                {
                    if(tick.Symbol=="BEL") signals?.Bel.Tick(tick.TimestampUtc);
                    if(tick.Symbol=="BEL" && !Volatile.Read(ref rejected)) research?.Submit(null,tick,now);
                    Queue(processors[tick.Symbol].Process(tick, now));
                }
            }
        }
        async Task Timer()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            var seconds = 0;
            Task? refresh=null;
            async Task Refresh()
            {
                try { await master.ResolveAsync(ct); }
                catch(Exception) { log.LogWarning("BEL master refresh unavailable."); }
            }
            while (await timer.WaitForNextTickAsync(ct))
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var processor in processors.Values) Queue(processor.FinalizeDue(now));
                if (now >= end) return;
                if (depth.Enabled && Environment.TickCount64-Interlocked.Read(ref lastFrame)>30000)
                    throw new TimeoutException("BEL socket heartbeat timeout.");
                if (++seconds % 10 == 0) await socket.SendTextAsync("ping", ct);
                if(research!=null && plan!=null && !Volatile.Read(ref rejected) && seconds%research.Throttle==0)
                {
                    var universe=research.Contracts;
                    if(universe==null && seconds%60==0 && (refresh==null || refresh.IsCompleted))
                        refresh=Refresh();
                    var changes=plan.Changes(universe,research.SpotForPlan,
                        symbols.Count+(depth.Enabled?1:0)+(cfg.LiveCollectorEnabled?1:0));
                    research.Monitor(plan.Active);
                    research.Planned=plan.Usage;
                    foreach(var change in changes) await socket.SendTextAsync(change,ct);
                }
            }
        }
        var tasks = new[] { Receive(), Timer() };
        await Task.WhenAny(tasks);
        linked.Cancel();
        try { await Task.WhenAll(tasks); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
    }

    private async Task PersistAsync(CancellationToken ct)
    {
        await foreach (var candle in _queue.Reader.ReadAllAsync(ct))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var services = scope.ServiceProvider;
                var saved = await services.GetRequiredService<IMarketCandleRepository>().UpsertAsync([candle], ct);
                if (saved.Inserted == 0 || candle.Symbol != "BEL") continue;
                if(candle.Interval==CandleInterval.OneMinute && candle.IsFinal) signals?.Finalized(candle.EndTimeUtc);
                try
                {
                    try { await services.GetRequiredService<IMarketRealtimePublisher>().PublishCandleAsync(candle, ct); }
                    catch(Exception) when(!ct.IsCancellationRequested) { log.LogWarning("BEL candle notification failed."); }
                    if(schedule!=null) {schedule.Submit(candle);continue;}
                    if (candle.Interval == CandleInterval.OneMinute)
                    {
                        var series = await services.GetRequiredService<BelEarlyWarningService>()
                            .SessionAsync(candle.EndTimeUtc, ct);
                        if (series.LastOrDefault() is { } latest && latest.TimestampUtc == candle.StartUtc)
                        {
                            services.GetService<BelPaperQueue>()?.Submit(latest);
                            await services.GetRequiredService<IBelWarningPublisher>().PublishWarningAsync(latest,ct);
                        }
                        continue;
                    }
                    if (candle.Interval != CandleInterval.FiveMinutes) continue;
                    var pressure = await services.GetRequiredService<BelPressureService>().AnalyzeAsync(candle.EndTimeUtc, ct);
                    await services.GetRequiredService<IBelPressurePublisher>().PublishPressureAsync(pressure, ct);
                }
                catch (ArgumentException) { log.LogDebug("BEL pressure requires a valid session prefix."); }
                catch (Exception) when (!ct.IsCancellationRequested)
                { log.LogWarning("Saved BEL candle but could not publish dashboard update."); }
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            { log.LogError("Persistence failed for {Symbol} at {Start}. Review coverage.", candle.Symbol, candle.StartUtc); }
        }
    }
}
