using System.Buffers.Binary;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Controllers;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static readonly DateTimeOffset T=NseCalendar.Open(new(2026,12,21)).AddHours(1);
    private static readonly MarketDepthOptions Defaults=new();
    private static readonly OrderBookImbalanceCalculator Calc=new(Defaults);
    private static SmartApiMarketDepthParser Parser()=>new("123",new(),Defaults);

    private static void Set(byte[] p,int offset,long value)=>BinaryPrimitives.WriteInt64LittleEndian(p.AsSpan(offset),value);
    private static byte[] Packet(long seq=7,DateTimeOffset? time=null)
    {
        var p=new byte[379];
        p[0]=3; p[1]=1;
        "123"u8.CopyTo(p.AsSpan(2));
        Set(p,27,seq); Set(p,35,(time??T).ToUnixTimeMilliseconds());
        Set(p,43,41025); Set(p,51,30); Set(p,67,1000);
        BinaryPrimitives.WriteDoubleLittleEndian(p.AsSpan(75),600);
        BinaryPrimitives.WriteDoubleLittleEndian(p.AsSpan(83),400);
        for(int i=0;i<10;i++)
        {
            int start=147+20*i;
            p[start]=(byte)(i<5?1:0);
            Set(p,start+2,i<5?50-i*10:10);
            Set(p,start+10,i<5?41020-i*5:41030+(i-5)*5);
            p[start+18]=2;
        }
        return p;
    }

    private static MarketDepthSnapshot Book(byte[]? p=null)
    {
        var quality=Parser().Parse(p??Packet(),T,out var book,out _);
        Assert.True(quality is MarketDepthQuality.VALID or MarketDepthQuality.PARTIAL);
        return book!;
    }

    [Fact]
    public void FiveLevelsMapPricesQuantitiesAndFlags()
    {
        var book=Book();
        Assert.Equal(T,book.ExchangeTimestampUtc);
        Assert.Equal(7,book.SequenceNumber);
        Assert.Equal(410.25m,book.LastTradedPrice);
        Assert.Equal(30,book.LastTradedQuantity);
        Assert.Equal(1000,book.CumulativeTradedVolume);
        Assert.Equal(5,book.BidLevels.Count);
        Assert.Equal(5,book.AskLevels.Count);
        Assert.Equal(new MarketDepthLevel(DepthSide.Bid,1,410.20m,50,2),book.BidLevels[0]);
        Assert.Equal(new MarketDepthLevel(DepthSide.Ask,5,410.50m,10,2),book.AskLevels[4]);
        Assert.Null(Book(Packet(0)).SequenceNumber);
    }

    [Theory]
    [InlineData("mode")]
    [InlineData("exchange")]
    [InlineData("token")]
    [InlineData("negativeQuantity")]
    [InlineData("negativeOrders")]
    [InlineData("zeroPrice")]
    [InlineData("negativePrice")]
    [InlineData("badTotal")]
    [InlineData("wrongSide")]
    [InlineData("flag")]
    [InlineData("locked")]
    [InlineData("crossed")]
    [InlineData("unsorted")]
    [InlineData("negativeVolume")]
    [InlineData("negativeSequence")]
    [InlineData("future")]
    public void MalformedFramesAreRejected(string defect)
    {
        var p=Packet();
        switch(defect)
        {
            case "mode": p[0]=2;break;
            case "exchange": p[1]=2;break;
            case "token": p[6]=88;break;
            case "negativeQuantity": Set(p,149,-1);break;
            case "negativeOrders": p[166]=255;break;
            case "zeroPrice": Set(p,157,0);break;
            case "negativePrice": Set(p,43,-1);break;
            case "badTotal": BinaryPrimitives.WriteDoubleLittleEndian(p.AsSpan(83),double.NaN);break;
            case "wrongSide": p[147]=0;break;
            case "flag": p[247]=7;break;
            case "locked": Set(p,257,41020);break;
            case "crossed": Set(p,257,41010);break;
            case "unsorted": Set(p,177,41025);break;
            case "negativeVolume": Set(p,67,-1);break;
            case "negativeSequence": Set(p,27,-1);break;
            case "future": Set(p,35,T.AddMilliseconds(1).ToUnixTimeMilliseconds());break;
        }
        Assert.Equal(MarketDepthQuality.INVALID,Parser().Parse(p,T,out var book,out _));
        Assert.Null(book);
    }

    [Fact]
    public void EveryTruncatedLengthIsRejected()
    {
        var p=Packet();
        var parser=Parser();
        for(int i=0;i<379;i++)
            Assert.Equal(MarketDepthQuality.INVALID,parser.Parse(p.AsSpan(0,i),T,out _,out _));
    }

    [Fact]
    public void RejectsStaleClosedDuplicateAndReorderedFrames()
    {
        var parser=Parser();
        Assert.Equal(MarketDepthQuality.VALID,parser.Parse(Packet(),T,out _,out _));
        Assert.Equal(MarketDepthQuality.DUPLICATE,parser.Parse(Packet(),T,out _,out _));
        Assert.Equal(MarketDepthQuality.OUT_OF_ORDER,parser.Parse(Packet(6),T,out _,out _));
        Assert.Equal(MarketDepthQuality.OUT_OF_ORDER,parser.Parse(Packet(8,T.AddSeconds(-1)),T,out _,out _));
        Assert.Equal(MarketDepthQuality.STALE,parser.Parse(Packet(8),T.AddSeconds(4),out _,out _));
        var closed=T.AddMinutes(315);
        Assert.Equal(MarketDepthQuality.MARKET_CLOSED,parser.Parse(Packet(9,closed),closed,out _,out _));
        var next=T.AddDays(1);
        Assert.Equal(MarketDepthQuality.VALID,parser.Parse(Packet(1,next),next,out _,out var gap));
        Assert.False(gap);
    }

    [Fact]
    public void CashAuctionAndStockDerivativeCloseAreIndependent()
    {
        var day=new DateOnly(2026,12,30);
        var close=NseCalendar.Close(day);
        var cash=Parser();
        Assert.Equal(MarketDepthQuality.VALID,cash.Parse(Packet(7,close.AddSeconds(-1)),close.AddSeconds(-1),out _,out _));
        Assert.Equal(MarketDepthQuality.MARKET_CLOSED,cash.Parse(Packet(8,close),close,out _,out _));
        var nfo=new SmartApiMarketDepthParser("123",new(),Defaults,2);
        var at=close.AddMinutes(10);
        var p=Packet(9,at);p[1]=2;
        Assert.Equal(MarketDepthQuality.VALID,nfo.Parse(p,at,out _,out _));
        var derivativeClose=NseCalendar.FuturesClose(day);
        p=Packet(10,derivativeClose);p[1]=2;
        Assert.Equal(MarketDepthQuality.MARKET_CLOSED,nfo.Parse(p,derivativeClose,out _,out _));
        Assert.Equal(MarketDepthQuality.INVALID,cash.Parse([3],close,out _,out _));
        Assert.Equal("INVALID_LENGTH",cash.LastRejectionReason);
    }

    [Fact]
    public void MeasuresActualLevelsAndSeparatesProviderTotals()
    {
        var m=Calc.Calculate(Book());
        Assert.Equal(410.2m,m.BestBid);
        Assert.Equal(410.3m,m.BestAsk);
        Assert.Equal(.1m,m.Spread);
        Assert.Equal(410.25m,m.MidPrice);
        Assert.Equal(10m/410.25m,m.SpreadPercent!.Value,15);
        Assert.Equal(150,m.VisibleBidQuantity);
        Assert.Equal(50,m.VisibleAskQuantity);
        Assert.Equal(2m/3,m.Obi1);
        Assert.Equal(.6m,m.Obi3);
        Assert.Equal(.5m,m.Obi5);
        Assert.Equal(80m/140,m.WeightedImbalance);
        Assert.Equal((410.3m*50+410.2m*10)/60,m.Microprice!.Value,15);
        Assert.Equal(m.Microprice-m.MidPrice,m.MicropriceDeviation);
        Assert.Equal(1m/3,m.BidConcentration);
        Assert.Equal(.2m,m.AskConcentration);
        Assert.Equal(50,m.LargestBid!.Value.Quantity);
        Assert.Equal(410.3m,m.LargestAsk!.Value.Price);
        Assert.Equal(3,m.BuySellQuantityRatio);
        Assert.Equal(.2m,m.ProviderTotalImbalance);
        Assert.Equal("BUY_IMBALANCE",m.Classification);
    }

    [Fact]
    public void MissingLevelIsNotZeroFilledOrPromoted()
    {
        var p=Packet();
        Array.Clear(p,167,20);
        var book=Book(p);
        Assert.Equal(MarketDepthQuality.PARTIAL,book.DataQuality);
        Assert.Equal(3,book.BidLevels[1].Level);
        var m=Calc.Calculate(book);
        Assert.NotNull(m.Obi1);
        Assert.Null(m.Obi3);
        Assert.Null(m.Obi5);
        Assert.Null(m.WeightedImbalance);
        Assert.Equal("INSUFFICIENT_DATA",m.Classification);
        Array.Clear(p,147,20);
        Assert.Null(Calc.Calculate(Book(p)).BestBid);
    }

    [Fact]
    public void ZeroDenominatorsAreUnavailable()
    {
        var p=Packet();
        for(int i=0;i<10;i++) Set(p,149+20*i,0);
        Array.Clear(p,75,16);
        var m=Calc.Calculate(Book(p));
        Assert.Null(m.Obi1); Assert.Null(m.Obi3); Assert.Null(m.Obi5);
        Assert.Null(m.Microprice); Assert.Null(m.ProviderTotalImbalance);
        Assert.Null(m.BuySellQuantityRatio); Assert.Null(m.WeightedImbalance);
        Assert.Equal("INSUFFICIENT_DATA",m.Classification);
    }

    [Theory]
    [InlineData(60,"STRONG_BUY_IMBALANCE")]
    [InlineData(25,"BUY_IMBALANCE")]
    [InlineData(-24,"NEUTRAL")]
    [InlineData(-25,"SELL_IMBALANCE")]
    [InlineData(-60,"STRONG_SELL_IMBALANCE")]
    public void BoundariesAreInclusive(int percent,string label)=>Assert.Equal(label,Calc.Classify(percent/100m));

    [Fact]
    public void RollingStatisticsUseElapsedTimeAndExcludeFuture()
    {
        var w=new MarketDepthRollingWindow(new(){StaleAfterMilliseconds=10000});
        var m=Calc.Calculate(Book());
        w.Add(T,m with{Obi5=0});
        w.Add(T.AddSeconds(1),m with{Obi5=1,Spread=.3m,VisibleBidQuantity=180});
        w.Add(T.AddSeconds(5),m with{Obi5=-1});
        var stats=w.Read(5,T.AddSeconds(4));
        Assert.Equal(2,stats.ValidObservationCount);
        Assert.Equal(.8,stats.Coverage,8);
        Assert.Equal(.75m,stats.TimeWeightedAverageImbalance);
        Assert.Equal(.5m,stats.AverageImbalance);
        Assert.Equal(.5,stats.StandardDeviation);
        Assert.Equal(1d,stats.SlopePerSecond);
        Assert.Equal(.2m,stats.SpreadExpansion);
        Assert.Equal(30m,stats.BidQuantityChange);
        Assert.Equal(1,w.Read(5,T.AddSeconds(7)).ValidObservationCount);
        Assert.Equal(0,w.Read(5,T.AddSeconds(20)).Coverage);
        w.Add(T.AddDays(1),m);
        Assert.Equal(1,w.Read(300,T.AddDays(1)).ValidObservationCount);
    }

    [Fact]
    public void TimeGapAndCapacityResetHistory()
    {
        var w=new MarketDepthRollingWindow(new(){MaxObservations=2});
        var m=Calc.Calculate(Book());
        for(int i=0;i<3;i++) w.Add(T.AddSeconds(i),m);
        Assert.Equal(1,w.Evicted);
        w.Add(T.AddSeconds(6),m);
        Assert.Equal(1,w.Read(60,T.AddSeconds(6)).ValidObservationCount);
        Assert.Equal(0,w.Read(60,T.AddSeconds(6)).Coverage);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now=T;
        public override DateTimeOffset GetUtcNow()=>Now;
    }

    private static BelMarketDepthService Service(MarketDepthOptions options,Clock clock)=>
        new(options,new(),clock,new InMemoryMarketDepthSnapshotStore(),
            new OrderBookImbalanceCalculator(options),new(options));

    private static async Task WaitFor(Func<bool> ready)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while(!ready()) await Task.Delay(5,timeout.Token);
    }

    [Fact]
    public void DisabledCannotProduceASignal()
    {
        using var service=Service(new(),new());
        service.Connected("123");
        Assert.False(service.TrySubmit(Packet(),T));
        var controller=new BelDepthController(service);
        Assert.Equal("DISABLED",controller.Status().CollectorStatus);
        Assert.Equal("UNAVAILABLE",controller.Status().Classification);
        Assert.Null(controller.Book().Snapshot);
        Assert.Null(controller.Latest().Snapshot);
        Assert.Null(controller.Imbalance().Imbalance);
        Assert.Empty(controller.Statistics().Statistics);
    }

    [Fact]
    public async Task ReconnectSequenceGapsAndFreshnessInvalidateTheRightState()
    {
        var clock=new Clock();
        using var service=Service(new(){Enabled=true},clock);
        await service.StartAsync(default);
        service.Connected("123");
        service.TrySubmit(Packet(),T);
        await WaitFor(()=>service.Read(false).Status.Accepted==1);
        var view=new BelDepthController(service).Book();
        Assert.Equal(6,view.Statistics.Count);
        Assert.Equal(.5m,view.Imbalance!.Obi5);
        service.TrySubmit(Packet(),T);
        service.TrySubmit(Packet(6),T);
        service.TrySubmit(Packet(10),T);
        await WaitFor(()=>service.Read(false).Status.Accepted==2);
        var status=service.Read().Status;
        Assert.Equal(1,status.PacketCounts["DUPLICATE"]);
        Assert.Equal(1,status.PacketCounts["OUT_OF_ORDER"]);
        Assert.Equal(0,status.Gaps);
        Assert.All(service.Read().Statistics,x=>Assert.Equal(2,x.ValidObservationCount));
        clock.Now=T.AddSeconds(4);
        Assert.Equal("STALE",service.Read().Status.Classification);
        Assert.Null(service.Read().Snapshot);
        Assert.Null(service.Read().Imbalance);
        service.Disconnected();
        Assert.Equal("DISCONNECTED",service.Read().Status.CollectorStatus);
        service.Connected("123");
        service.TrySubmit(Packet(1,clock.Now),clock.Now);
        await WaitFor(()=>service.Read(false).Status.Accepted==3);
        Assert.Equal(1,service.Read().Status.Reconnects);
        Assert.All(service.Read().Statistics,x=>Assert.Equal(1,x.ValidObservationCount));
        service.TrySubmit([3],clock.Now);
        await WaitFor(()=>service.Read(false).Status.ProcessingErrors==1);
        Assert.NotNull(service.Read().Snapshot);
        Assert.Equal(MarketDepthQuality.INVALID,service.Read().Status.LastPacketQuality);
        clock.Now=clock.Now.AddSeconds(4);
        Assert.Null(service.Read().Snapshot);
        await service.StopAsync(default);
        Assert.False(service.TrySubmit(Packet(),clock.Now));
    }

    [Fact]
    public void BoundedQueueReportsLossWithoutWaiting()
    {
        using var service=Service(new(){Enabled=true,ChannelCapacity=1},new());
        service.Connected("123");
        Assert.True(service.TrySubmit(Packet(),T));
        Assert.False(service.TrySubmit(Packet(),T));
        Assert.Equal(1,service.Read().Status.Dropped);
        Assert.Null(service.Read().Snapshot);
    }

    [Fact]
    public void PreservesQuoteCandleVolumeAndLtp()
    {
        var decoder=new BelQuoteDecoder(new Dictionary<string,string>{{"123","BEL"}},T);
        var quote=Packet()[..123];
        quote[0]=2;
        Assert.Null(decoder.Decode(quote,T)!.IncrementalVolume);
        Assert.Null(decoder.Decode(Packet(),T));
        Set(quote,27,8); Set(quote,67,1007);
        Assert.Equal(7,decoder.Decode(quote,T)!.IncrementalVolume);
        var ltp=quote[..51]; ltp[0]=1;
        Assert.Equal(410.25m,SmartApiBinaryTickParser.Parse(ltp,"123")!.Price);
        Assert.Null(SmartApiBinaryTickParser.Parse(Packet(),"123"));
        using var request=JsonDocument.Parse(SmartApiWebSocketProtocol.BuildBelDepthSubscription("123","test"));
        var parameters=request.RootElement.GetProperty("params");
        Assert.Equal(3,parameters.GetProperty("mode").GetInt32());
        var set=parameters.GetProperty("tokenList")[0];
        Assert.Equal(1,set.GetProperty("exchangeType").GetInt32());
        Assert.Equal("123",set.GetProperty("tokens")[0].GetString());
    }

    [Fact]
    public void EmptyAndCustomWeightsRespectAvailability()
    {
        var empty=Packet();
        Array.Clear(empty,147,200);
        var missing=Calc.Calculate(Book(empty));
        Assert.Null(missing.BestBid);
        Assert.Null(missing.VisibleAskQuantity);
        Assert.Null(missing.WeightedImbalance);
        Assert.Equal("INSUFFICIENT_DATA",missing.Classification);
        var uniform=new OrderBookImbalanceCalculator(new(){Weights=[1,1,1,1,1]});
        Assert.Equal(.5m,uniform.Calculate(Book()).WeightedImbalance);
        var extreme=Packet();
        for(int i=0;i<5;i++)
        {
            Set(extreme,149+20*i,long.MaxValue);
            Set(extreme,249+20*i,0);
        }
        var result=Calc.Calculate(Book(extreme));
        Assert.Equal(1m,result.Obi5);
        Assert.Equal(1m,result.WeightedImbalance);
        Assert.Null(result.BuySellQuantityRatio);
    }

    [Fact]
    public void RollingWindowsClipPriorHoldAndDoNotExtrapolateStaleBooks()
    {
        var w=new MarketDepthRollingWindow(new(){StaleAfterMilliseconds=3000});
        var m=Calc.Calculate(Book());
        w.Add(T,m);
        w.Add(T.AddSeconds(2),m with{Obi5=-.5m});
        var result=w.Read(5,T.AddSeconds(6));
        Assert.Equal(1,result.ValidObservationCount);
        Assert.Equal(.8,result.Coverage,7);
        Assert.Equal(-.25m,result.TimeWeightedAverageImbalance);
        Assert.Null(result.CurrentImbalance);
        Assert.Null(result.SlopePerSecond);
        w.Add(T.AddSeconds(7),m with{Obi5=null});
        Assert.Equal(0,w.Read(60,T.AddSeconds(7)).ValidObservationCount);
    }

    [Fact]
    public void CalendarRejectsHolidayAndHandlesOpenBoundary()
    {
        var open=T.AddHours(-1);
        var holiday=new SmartApiMarketDepthParser("123",new([NseCalendar.Date(T)]),Defaults);
        Assert.Equal(MarketDepthQuality.MARKET_CLOSED,holiday.Parse(Packet(),T,out _,out _));
        Assert.Equal(MarketDepthQuality.VALID,Parser().Parse(Packet(1,open),open,out _,out _));
        var early=open.AddMilliseconds(-1);
        Assert.Equal(MarketDepthQuality.MARKET_CLOSED,Parser().Parse(Packet(1,early),early,out _,out _));
    }

    [Fact]
    public void OptionsFailClosed()
    {
        Defaults.Validate();
        Assert.Throws<InvalidOperationException>(()=>new MarketDepthOptions{Levels=20}.Validate());
        Assert.Throws<InvalidOperationException>(()=>new MarketDepthOptions{BuyThreshold=.7m}.Validate());
        Assert.Throws<InvalidOperationException>(()=>new MarketDepthOptions{Weights=[1,2]}.Validate());
        Assert.Throws<InvalidOperationException>(()=>new MarketDepthOptions{EnableRawArchive=true}.Validate());
        Assert.Throws<InvalidOperationException>(()=>new MarketDepthOptions{RollingWindowsSeconds=[0]}.Validate());
    }

    [Fact]
    public async Task SignalRThrottlesAndCommunicatesStaleState()
    {
        var clock=new Clock();
        var hub=new HubCapture();
        var options=new MarketDepthOptions{Enabled=true};
        using var service=Service(options,clock);
        using var sender=new BelDepthPublisher(service,options,hub,clock,NullLogger<BelDepthPublisher>.Instance);
        await service.StartAsync(default);
        service.Connected("123");
        service.TrySubmit(Packet(),T);
        await WaitFor(()=>service.Read(false).Status.Accepted==1);
        await sender.PublishDueAsync(default);
        Assert.Empty(hub.Events);
        options.EnableSignalR=true;
        await sender.PublishDueAsync(default);
        Assert.Equal(new[]{"BelDepthStatusChanged","BelDepthUpdated","BelOrderBookImbalanceUpdated"},hub.Events);
        service.TrySubmit(Packet(8),T);
        await WaitFor(()=>service.Read(false).Status.Accepted==2);
        await sender.PublishDueAsync(default);
        Assert.Equal(3,hub.Events.Count);
        clock.Now=T.AddSeconds(1);
        await sender.PublishDueAsync(default);
        Assert.Equal(5,hub.Events.Count);
        clock.Now=T.AddSeconds(4);
        await sender.PublishDueAsync(default);
        Assert.Equal(6,hub.Events.Count);
        Assert.Equal("BelDepthStatusChanged",hub.Events[^1]);
        await service.StopAsync(default);
    }

    private sealed class HubCapture:IHubContext<MarketHub>,IHubClients,IClientProxy
    {
        public List<string> Events {get;}=[];
        public IHubClients Clients=>this;
        public IGroupManager Groups=>throw new NotSupportedException();
        public IClientProxy Group(string name){Assert.Equal(MarketHub.BelGroup,name);return this;}
        public Task SendCoreAsync(string method,object?[] args,CancellationToken token=default)
        { Assert.Single(args); Events.Add(method); return Task.CompletedTask; }
        public IClientProxy All=>throw new NotSupportedException();
        IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> ids)=>throw new NotSupportedException();
        IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> names)=>throw new NotSupportedException();
        public IClientProxy AllExcept(IReadOnlyList<string> ids)=>throw new NotSupportedException();
        public IClientProxy Client(string id)=>throw new NotSupportedException();
        public IClientProxy GroupExcept(string name,IReadOnlyList<string> ids)=>throw new NotSupportedException();
        public IClientProxy User(string id)=>throw new NotSupportedException();
        public IClientProxy Users(IReadOnlyList<string> ids)=>throw new NotSupportedException();
    }
}
