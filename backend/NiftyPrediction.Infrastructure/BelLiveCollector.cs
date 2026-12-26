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
        if (time < open || time >= open.AddMinutes(375)) return null;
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
    IServiceScopeFactory scopes, ILogger<BelLiveCollector> log, IBelMarketDepthService depth) : BackgroundService
{
    private readonly Channel<MarketCandle> _queue = Channel.CreateBounded<MarketCandle>(1024);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var save = PersistAsync(ct);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var now = DateTimeOffset.UtcNow;
                var day = NseCalendar.Date(now);
                var open = NseCalendar.Open(day);
                if (calendar.IsTradingDay(day) && now >= open.AddMinutes(-2) && now < open.AddMinutes(375))
                {
                    try { await StreamAsync(open.AddMinutes(375).AddSeconds(5), ct); }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    { log.LogWarning("BEL stream interrupted ({Type}). Check session gaps.", ex.GetType().Name); }
                    finally { if (depth.Enabled) depth.Disconnected(); }
                }
                await Task.Delay(TimeSpan.FromSeconds(15), ct);
            }
        }
        finally { _queue.Writer.TryComplete(); await save; }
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
        long lastFrame=Environment.TickCount64;
        var decoder = new BelQuoteDecoder(symbols, DateTimeOffset.UtcNow);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var ct = linked.Token;
        void Queue(MarketTickProcessorResult result)
        {
            if (result.MissingDataDetected) log.LogWarning("BEL stream has incomplete coverage.");
            foreach (var bar in result.FinalizedCandles)
                if ((bar.Symbol == "BEL" || bar.Interval == CandleInterval.FiveMinutes) && !_queue.Writer.TryWrite(bar))
                    log.LogError("BEL persistence queue full. Missing {Symbol} at {Start}", bar.Symbol, bar.StartUtc);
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
                if(depth.Enabled && frame.Payload.Length>0 && frame.Payload[0]==SmartApiMarketDepthParser.Mode)
                {
                    depth.TrySubmit(frame.Payload,now);
                    continue;
                }
                if (decoder.Decode(frame.Payload, now) is { } tick)
                    Queue(processors[tick.Symbol].Process(tick, now));
            }
        }
        async Task Timer()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            var seconds = 0;
            while (await timer.WaitForNextTickAsync(ct))
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var processor in processors.Values) Queue(processor.FinalizeDue(now));
                if (now >= end) return;
                if (depth.Enabled && Environment.TickCount64-Interlocked.Read(ref lastFrame)>30000)
                    throw new TimeoutException("BEL socket heartbeat timeout.");
                if (++seconds % 10 == 0) await socket.SendTextAsync("ping", ct);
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
                try
                {
                    try { await services.GetRequiredService<IMarketRealtimePublisher>().PublishCandleAsync(candle, ct); }
                    catch(Exception) when(!ct.IsCancellationRequested) { log.LogWarning("BEL candle notification failed."); }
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
