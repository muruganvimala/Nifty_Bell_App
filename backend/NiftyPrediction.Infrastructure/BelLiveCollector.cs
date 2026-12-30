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
    private readonly Dictionary<string,(DateTimeOffset Time,long Seq,long Total,long Price)> _previous = new();
    private long indexOrdinal;
    public (DateTimeOffset Time,long Sequence,long CumulativeVolume)? LastPreOpenBaseline {get;private set;}

    public MarketTick? Decode(ReadOnlySpan<byte> frame, DateTimeOffset now)
    {
        LastPreOpenBaseline=null;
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
        if (time < open)
        {
            // Keep an actual pre-open buffer-period cumulative baseline, never count auction volume as CTS volume.
            if(symbol=="BEL" && subscribed<=open && time>=open.AddMinutes(-1) &&
                (!_previous.TryGetValue(token,out var prior) || time>prior.Time || time==prior.Time && seq>prior.Seq))
            {
                _previous[token]=(time,seq,total,price);
                LastPreOpenBaseline=(time,seq,total);
            }
            return null;
        }
        if(time>=NseCalendar.Close(NseCalendar.Date(now),symbol)) return null;
        decimal? delta = null;
        if (_previous.TryGetValue(token, out var prev) && prev.Time >= open.AddMinutes(-1))
        {
            // Index feed sequence numbers are not available under the SmartAPI contract.
            if (time < prev.Time || time==prev.Time && (symbol=="BEL"?seq<=prev.Seq:price==prev.Price)) return null;
            if (symbol == "BEL" && total >= prev.Total && ms/60000 - prev.Time.ToUnixTimeMilliseconds()/60000 <= 1)
                delta = total - prev.Total;
        }
        _previous[token] = (time,seq,total,price);
        return symbol=="BEL"?new MarketTick(symbol,time,price/100m,delta,$"{token}:{ms}:{seq}",seq):
            new MarketTick(symbol,time,price/100m,null,$"{token}:{ms}:{now.UtcTicks}:{++indexOrdinal}");
    }
}

public sealed class BelLiveCollector(BelUniverse master, ISmartApiSessionProvider sessions,
    IMarketWebSocketConnectionFactory factory, IOptions<SmartApiOptions> options, NseCalendar calendar,
    IServiceScopeFactory scopes, ILogger<BelLiveCollector> log, IBelMarketDepthService depth,
    BelDerivativesService? derivatives=null,DerivativeOptions? settings=null,
    BelObservationSchedule? schedule=null,ObservationSignals? signals=null,IMarketDataArchive? archive=null) : BackgroundService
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
                if ((signals?.Session==null || signals.Session==day) && calendar.IsTradingDay(day) && now >= open.AddMinutes(-2) && now < close)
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
        log.LogInformation("BEL quote subscription symbols: {Symbols}",string.Join(",",symbols.Values.Order()));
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
        var auctionSegment=Guid.NewGuid().ToString("N");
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
                // CAS is archived as genuine raw cash observations only, isolated from candle/microstructure features.
                if(archive?.Enabled==true && frame.Payload.Length is 123 or 379 && frame.Payload[1]==1 &&
                    frame.Payload[0] is 2 or 3 && NseCalendar.Auction(NseCalendar.Date(now),true) is {} auction)
                {
                    var token=Encoding.ASCII.GetString(frame.Payload,2,25).TrimEnd('\0',' ');
                    var milliseconds=BinaryPrimitives.ReadInt64LittleEndian(frame.Payload.AsSpan(35));
                    var cashClose=NseCalendar.Close(NseCalendar.Date(now));
                    if(symbols.GetValueOrDefault(token)=="BEL" && milliseconds>=cashClose.ToUnixTimeMilliseconds() &&
                        milliseconds<auction.End.ToUnixTimeMilliseconds() && milliseconds<=now.ToUnixTimeMilliseconds())
                    {
                        var observed=DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
                        archive.TryAppend(new(null,null,null,null,null,[],now,Regime:new("cash_auction_observations",observed,now,
                            "UNVERIFIED_AUCTION_FIELDS", "SmartAPI",auctionSegment,new {InstrumentToken=token,Mode=frame.Payload[0],
                                Phase=observed<auction.Start?"TRANSITION":"AUCTION",RawPacket=Convert.ToBase64String(frame.Payload)},
                            "INDICATIVE_AND_MATCHED_FIELDS_UNVERIFIED")));
                        continue;
                    }
                }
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
                    if(tick.Symbol=="BEL" && archive?.Enabled==true)
                        archive.TryAppend(new(null,null,null,null,null,[],now,Regime:new("cash_quote_observations",tick.TimestampUtc,now,
                            tick.IncrementalVolume==null?"VOLUME_UNAVAILABLE":"OBSERVED","SmartAPI.Quote",auctionSegment,
                            new {Tick=tick,CumulativeVolume=BinaryPrimitives.ReadInt64LittleEndian(frame.Payload.AsSpan(67))},
                            tick.IncrementalVolume==null?"NO_VERIFIED_VOLUME_BASELINE":null)));
                    if(tick.Symbol=="BEL") signals?.Bel.Tick(tick.TimestampUtc);
                    if(tick.Symbol=="BEL" && !Volatile.Read(ref rejected)) research?.Submit(null,tick,now);
                    Queue(processors[tick.Symbol].Process(tick, now));
                }
                else if(archive?.Enabled==true && decoder.LastPreOpenBaseline is {} baseline)
                    archive.TryAppend(new(null,null,null,null,null,[],now,Regime:new("cash_quote_observations",baseline.Time,now,
                        "PREOPEN_BASELINE","SmartAPI.Quote",auctionSegment,new {baseline.Sequence,baseline.CumulativeVolume},null)));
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
                    if(now>=NseCalendar.Close(NseCalendar.Date(now))) continue; // retain authorized NFO subscriptions to their own close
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
