using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Hubs;
using NseMcpApi.Controllers;
using NseMcpApi;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static readonly DateTimeOffset Open7=NseCalendar.Open(new(2026,12,21));
    private static MarketCandle[] Series7(int direction,int count=90)=>Enumerable.Range(0,count).Select(i=>{
        decimal price=400+i*direction*.2m;
        return new MarketCandle("BEL",CandleInterval.OneMinute,Open7.AddMinutes(i),price,price+.1m,price-.1m,
            price,100,true,CandleDataQuality.HistoricalValidated);
    }).ToArray();
    private static BelMarketRegimeResult[] Calc7(MarketCandle[] rows,int minutes=90)=>
        new BelMarketRegimeCalculator(new(),new()).Calculate(Open7.AddMinutes(minutes),rows,[]);
    [Theory]
    [InlineData(1,"STRONG_UPTREND")]
    [InlineData(-1,"STRONG_DOWNTREND")]
    [InlineData(0,"SIDEWAYS")]
    public void RegimeTrendAndWarmup(int direction,string expected)
    {
        var rows=Calc7(Series7(direction));
        Assert.Equal("WARMUP",rows[49].MissingReason);
        Assert.Equal("PERSISTENCE",rows[50].MissingReason);
        Assert.Equal(expected,rows[^1].Regime.Trend);
        Assert.Null(rows[^1].Advanced);
        Assert.False(rows[^1].Availability["OBI"]);
        Assert.False(rows[^1].Availability["Futures"]);
        Assert.Null(rows[^1].Features!.Context.Broad);
        Assert.All(rows[^1].Features!.Context.RelativeStrength.Values,Assert.Null);
    }
    [Fact]
    public void RegimeCompressionAndShock()
    {
        var rows=Series7(0);
        for(int i=88;i<90;i++) rows[i]=new("BEL",CandleInterval.OneMinute,Open7.AddMinutes(i),
            400,405,395,397,900,true,CandleDataQuality.HistoricalValidated);
        var results=Calc7(rows);
        Assert.Equal("RANGE_COMPRESSION",results[87].Regime.Structure);
        Assert.Equal("MARKET_SHOCK",results[89].Regime.Structure);
        Assert.Equal("EXTREME_VOLATILITY",results[89].Regime.Volatility);
    }
    [Fact]
    public void RegimePostFallAndRecovery()
    {
        var c=new BelMarketRegimeCalculator(new(),new());
        var f=Calc7(Series7(0))[^1].Features! with {Drawdown=-.01m,Bounce=.0001m};
        var baseState=c.Classify(f,RegimeState.Unknown);
        Assert.Equal("POST_FALL_CONSOLIDATION",baseState.Structure);
        var recovery=c.Classify(f with {Bounce=.005m,R3=.004m,Slope9=.2m},baseState);
        var tr=new BelRegimeTransitionService(new());
        tr.Observe(T,baseState,[]);tr.Observe(T.AddMinutes(1),baseState,[]);
        tr.Observe(T.AddMinutes(2),recovery,[]);
        var change=Assert.Single(tr.Observe(T.AddMinutes(3),recovery,[]).Changes);
        Assert.Equal("CONSOLIDATION_TO_RECOVERY",change.Name);
        Assert.Equal(T.AddMinutes(2),change.FirstDetectedUtc);
        Assert.Equal(T.AddMinutes(3),change.ConfirmedUtc);
    }
    [Fact]
    public void RegimeIgnoresOneBarReversalAndResets()
    {
        var tr=new BelRegimeTransitionService(new());
        var s=new RegimeState("SIDEWAYS","NORMAL_VOLATILITY","UNKNOWN");
        tr.Observe(T,s,[]);tr.Observe(T.AddMinutes(1),s,[]);
        Assert.Equal(s,tr.Observe(T.AddMinutes(2),s with {Trend="WEAK_DOWNTREND"},[]).State);
        Assert.Empty(tr.Observe(T.AddMinutes(3),s,[]).Changes);
        Assert.Equal(RegimeState.Unknown,tr.Observe(T.AddDays(1),s,[]).State);
    }
    [Fact]
    public void RegimeNoFutureAndNoGapBridging()
    {
        var bars=Series7(-1);
        Assert.Equal(JsonSerializer.Serialize(Calc7(bars[..70],70)),JsonSerializer.Serialize(Calc7(bars)[..70]));
        Assert.Equal("GAP_OR_INVALID_SESSION_PREFIX",Calc7(bars.Where((_,i)=>i!=60).ToArray())[^1].MissingReason);
        Assert.Null(Calc7([..bars,bars[60]])[^1].Features);
        Assert.Empty(new BelMarketRegimeCalculator(new(),new([NseCalendar.Date(T)])).Calculate(T,bars,[]));
    }
    [Fact]
    public void RegimeClockGatesAndMissingGroups()
    {
        var o=new MarketRegimeOptions();
        var service=new BelMarketRegimeService(null!,new Clock(),o,new(o,new()),new());
        var r=Calc7(Series7(1),60)[^1];
        var book=new MicroContext(T,T.AddSeconds(2),.5m,null,null);
        Assert.Throws<InvalidOperationException>(()=>service.Attach(r,null,null,T,T.AddSeconds(8)));
        Assert.Null(service.Attach(r,book,null,T,T).Advanced!.Micro);
        Assert.True(service.Attach(r,book,null,T,T.AddSeconds(2)).Availability["OBI"]);
        Assert.Throws<ArgumentException>(()=>new MarketRegimeOptions{Persistence=0}.Validate());
    }
    [Fact]
    public async Task RegimeApiHubAndRoundTrip()
    {
        var o=new MarketRegimeOptions{Live=true,SignalR=true};
        var clock=new Clock();
        var hub=new HubCapture();
        using var h=new Harness();
        using var sp=new ServiceCollection().BuildServiceProvider();
        using var publisher=new BelRegimePublisher(o,clock,sp.GetRequiredService<IServiceScopeFactory>(),hub,
            null!,null!,h.Archive,new());
        var controller=new BelRegimeController(null!,o,publisher,new ObservationProfile("LiveObservation",
            NseCalendar.Date(T),false,false,false,false,"",null));
        Assert.Empty(await controller.History(null,default));
        var bars=Series7(0);
        bars[88]=new("BEL",CandleInterval.OneMinute,Open7.AddMinutes(88),400,405,395,397,900,true,CandleDataQuality.Complete);
        var r=Calc7(bars)[^1];
        Assert.NotEmpty(r.Transitions);
        await publisher.PublishAsync(r,default);await publisher.PublishAsync(r,default);
        Assert.Single(hub.Events,"BelRegimeChanged");
        Assert.Single(hub.Events,"BelRegimeTransitionDetected");
        Assert.Single(hub.Events,"BelRegimeStatusChanged");
        await h.Worker.StartAsync(default);
        foreach(var packet in BelRegimePublisher.Packets(r,"test")) Assert.True(h.Archive.TryAppend(packet));
        await h.Worker.StopAsync(default);
        var files=h.Store.Scan().ToArray();
        Assert.Equal(2,files.Length);
        foreach(var (dir,m) in files)
        {
            Assert.Equal(BelMarketRegimeResult.Version,m.FeatureVersion);
            var rows=await h.Files.ReadAsync(dir,m,m.Files[0],default);
            Assert.All(rows,x=>Assert.True(x.IsSynthetic && x is RegimeRow));
        }
        _output.WriteLine("REGIME-ROOT "+h.Options.RootPath);
    }
}
