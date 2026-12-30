using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Controllers;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static readonly LiquidityOptions Liquid=new() {Enabled=true};
    private static BelLiquidityDetectionService Detection(Clock clock,LiquidityOptions o) =>
        new(o,FlowOptions,new LiquidityCalculator(o,Defaults),new LiquidityStatistics(o),
            new LiquidityEvents(o),clock);

    private sealed class Replay
    {
        public readonly Clock Clock=new();
        public readonly BelLiquidityDetectionService Detector;
        public readonly BelOrderFlowService Flow=Engine(FlowOptions);
        private int _index;
        public Replay(LiquidityOptions? options=null) { Detector=Detection(Clock,options??Liquid); }
        public LiquidityView View=>Detector.Read(Receiving);
        public void Push(MarketDepthSnapshot q)
        {
            Clock.Now=q.ReceivedTimestampUtc;
            Flow.Accept(q);
            Detector.Accept(q,Calc.Calculate(q),Flow.Current);
        }
        public void Tick(long bid=100000,long ask=200000,decimal bp=100,decimal ap=100.05m)
        {
            var time=T.AddMilliseconds(_index*250);
            var q=Quote(_index++,bid,ask,bp,ap);
            Push(q with {ExchangeTimestampUtc=time,ReceivedTimestampUtc=time,
                BidLevels=q.BidLevels.Select(l=>l.Level==1?l:l with {Quantity=0}).ToArray(),
                AskLevels=q.AskLevels.Select(l=>l.Level==1?l:l with {Quantity=0}).ToArray()});
        }
        public void Fill(int n=24,long bid=100000,long ask=200000)
        { for(int i=0;i<n;i++) Tick(bid,ask); }
    }

    [Theory]
    [InlineData(30000,200000,70,0,"EXTREME","NORMAL")]
    [InlineData(100000,80000,0,60,"NORMAL","HIGH")]
    [InlineData(70000,200000,30,0,"WATCH","NORMAL")]
    [InlineData(30000,80000,70,60,"EXTREME","HIGH")]
    public void PersistentSideLoss(long b,long a,int bd,int ad,string bs,string ass)
    {
        var r=new Replay();
        r.Fill();
        r.Fill(12,b,a);
        Assert.Empty(r.View.ActiveEvents);
        r.Tick(b,a);
        var x=r.View.Latest!.Snapshot;
        Assert.Equal(bd,x.Bid.DropPercent);
        Assert.Equal(ad,x.Ask.DropPercent);
        Assert.Equal(bs,x.Bid.Severity);
        Assert.Equal(ass,x.Ask.Severity);
        if (bd>0 && ad>0)
            Assert.Equal(LiquidityClassification.TWO_SIDED_LIQUIDITY_VACUUM,r.View.Latest.Classification);
    }

    [Fact]
    public void RefillsCountOnlyRecoveredShares()
    {
        var r=new Replay();
        r.Fill();
        r.Tick(20000);
        r.Tick(80000);
        r.Fill(14,80000);
        var f=r.View.Latest!.Snapshot.Bid.Replenishment;
        Assert.Equal(60000,f.Quantity);
        Assert.Equal(75,f.Percentage);
        Assert.Equal(1,f.EventCount);
        Assert.True(f.Persistent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AbsorptionRequiresSustainedOpposingFlowAndRefills(bool buy)
    {
        var r=new Replay();
        r.Fill(24,100000,100000);
        Absorption Side()=>buy?r.View.Latest!.Buying:r.View.Latest!.Selling;
        string prefix=buy?"BUY_":"SELL_";
        for(int i=1;i<=14;i++)
        {
            long replenished=i%2==1?90000:100000;
            long other=100000+i*20000;
            r.Tick(buy?replenished:other,buy?other:replenished);
            if(i==1) Assert.Equal("INSUFFICIENT_EVIDENCE",Side().Classification);
        }
        Assert.Equal(prefix+"ABSORPTION_CANDIDATE",Side().Classification);
        Assert.False(Side().TradeConfirmed);
        Assert.True(Side().ObservedUtc<Side().DetectedUtc);
        r.Tick(buy?90000:400000,buy?400000:90000);
        r.Tick(buy?100000:420000,buy?420000:100000);
        Assert.Equal(prefix+"ABSORPTION_STRENGTHENING",Side().Classification);
        r.Tick(bp:buy?99.95m:100,ap:buy?100.05m:100.10m);
        Assert.Equal(prefix+"ABSORPTION_FAILED",Side().Classification);
        Assert.True(Side().FailedUtc>Side().DetectedUtc);
        var closed=Assert.Single(r.View.History,e=>e.EventType==prefix+"ABSORPTION");
        Assert.Equal(Side().FailedUtc,closed.AbsorptionTimeline!.FailedUtc);
        var defence=buy?r.View.Latest!.Support:r.View.Latest!.Resistance;
        Assert.EndsWith("DEFENCE_FAILED",defence.Classification);
        r.Tick();
        Assert.EndsWith("RECLAIMED",(buy?r.View.Latest!.Support:r.View.Latest!.Resistance).Classification);
    }

    [Fact]
    public void MisalignedFlowCannotJoinCurrentBook()
    {
        var r=new Replay();
        r.Push(Quote(0));
        r.Push(Quote(1));
        r.Clock.Now=T.AddSeconds(2);
        var q=Quote(2);
        r.Detector.Accept(q,Calc.Calculate(q),r.Flow.Current);
        Assert.Null(r.View.Latest);
        Assert.Equal("UNALIGNED_FLOW",r.View.Status.MissingDataReason);
    }

    [Fact]
    public void PriorMediansAndLowerLowDivergence()
    {
        var r=new Replay();
        r.Fill();
        r.Tick(10000,400000);
        Assert.Equal(90,r.View.Statistics[0].BidDropPercent);
        Assert.Equal(100000,r.View.Statistics[0].MedianBid);
        r.Tick(20000,400000,99.99m);
        Assert.Contains(r.View.Latest!.Divergences,x=>x.Type=="LOWER_LOW_FLOW_IMPROVING");
        Assert.Contains(r.View.Latest.Divergences,x=>x.Type=="PRICE_DOWN_BID_IMPROVING");
    }

    [Fact]
    public void HysteresisKeepsWatchUntilRecovery()
    {
        var r=new Replay();
        r.Fill();
        r.Fill(13,70000);
        var id=Assert.Single(r.View.ActiveEvents).Id;
        r.Tick(73000);
        Assert.Equal(id,Assert.Single(r.View.ActiveEvents).Id);
        r.Tick(76000);
        Assert.Empty(r.View.ActiveEvents);
        Assert.Equal(id,Assert.Single(r.View.History).Id);
    }

    [Fact]
    public void CutoffIsNeitherReductionNorCancellation()
    {
        var r=new Replay();
        r.Push(Quote(0,100,100));
        r.Push(Quote(1,100,100,100.05m,100.10m));
        var x=r.View.Latest!.Snapshot.Bid;
        Assert.Equal(1,x.BoundaryExits);
        Assert.Equal(0,x.ReducedAtSamePrice);
        Assert.Equal(0,x.Disappeared);
        Assert.Equal(0,x.MatchedDropPercent);
        Assert.Empty(r.View.ActiveEvents);
    }

    [Fact]
    public void StaleReadInvalidatesActiveEvents()
    {
        var r=new Replay();
        r.Fill(); r.Fill(15,30000);
        var stale=r.Detector.Read(Receiving with {DataQuality=MarketDepthQuality.STALE});
        Assert.Empty(stale.ActiveEvents);
        Assert.Null(stale.Latest);
        Assert.Contains(stale.History,e=>e.EventType=="BID_DISAPPEARANCE");
        Assert.All(stale.History,e=>Assert.Equal(LiquidityEventState.INVALIDATED,e.State));
    }

    [Fact]
    public void StableEventIdImmutablePastAndCooldown()
    {
        var r=new Replay();
        r.Fill(); r.Fill(13,30000);
        var original=Assert.Single(r.View.ActiveEvents,e=>e.EventType=="BID_DISAPPEARANCE");
        Assert.Single(r.View.ActiveEvents,e=>e.EventType=="VACUUM");
        r.Fill(12,30000);
        var updated=Assert.Single(r.View.ActiveEvents,e=>e.EventType=="BID_DISAPPEARANCE");
        Assert.Equal(original.Id,updated.Id);
        Assert.True(updated.UpdatedUtc>original.UpdatedUtc);
        Assert.Equal(LiquidityEventState.DETECTED,original.State);
        Assert.Null(original.ResolutionUtc);
        r.Tick();
        Assert.Equal(LiquidityEventState.RESOLVED,Assert.Single(r.View.History,e=>e.Id==original.Id).State);
        Assert.Equal(30000,original.Latest.Bid.VisibleQuantity);
        Assert.True(r.View.Status.Diagnostics.SuppressedDuplicates>0);
        r.Fill(); r.Fill(15,30000);
        Assert.DoesNotContain(r.View.ActiveEvents,e=>e.EventType=="BID_DISAPPEARANCE");
    }

    [Fact]
    public void ExpiryAndHistoryAreBounded()
    {
        var r=new Replay(new(){Enabled=true,EventExpirySeconds=4,MaxHistory=1});
        r.Fill(); r.Fill(40,30000,80000);
        Assert.Empty(r.View.ActiveEvents);
        Assert.Equal(LiquidityEventState.EXPIRED,Assert.Single(r.View.History).State);
        Assert.True(r.View.Status.Diagnostics.HistoryEvictions>0);
    }

    [Fact]
    public void SpreadStressRecoversAndUsesOnlyPriorSeconds()
    {
        var r=new Replay();
        r.Fill();
        r.Tick(ap:100.15m);
        Assert.Equal(3,r.View.Latest!.Snapshot.Spread.ExpansionRatio);
        Assert.Equal("EXTREME_SPREAD",r.View.Latest.Snapshot.Spread.Classification);
        Assert.Null(r.View.Latest.Snapshot.Spread.ZScore);
        r.Tick();
        Assert.Equal("SPREAD_RECOVERY",r.View.Latest!.Snapshot.Spread.Classification);
    }

    [Fact]
    public void NoDepthDenominatorAndMissingSeconds()
    {
        var r=new Replay();
        r.Fill(25,0,0);
        Assert.Null(r.View.Latest!.Snapshot.Bid.DropPercent);
        Assert.Null(r.View.Latest.Snapshot.Ask.MatchedDropPercent);
        var stats=new LiquidityStatistics(Liquid);
        var obi=Calc.Calculate(Quote(0));
        for(int i=0;i<50;i++) stats.Observe(T.AddMilliseconds(i),obi);
        var w=stats.Observe(T.AddSeconds(5),obi)[0];
        Assert.Equal(.2,w.Coverage);
        Assert.Equal("COVERAGE",w.MissingDataReason);
        Assert.Equal(0,stats.Observe(T.AddSeconds(306),obi)[^1].Observations);
        Assert.Equal(51,stats.EvictedObservations);
    }

    [Theory]
    [InlineData("sequence")]
    [InlineData("order")]
    [InlineData("partial")]
    [InlineData("session")]
    [InlineData("timestamp")]
    public void LiquidityRejectsDiscontinuity(string type)
    {
        var r=new Replay();
        r.Push(Quote(0));
        r.Push(Quote(1));
        var q=Quote(2);
        r.Push(type switch
        {
            "sequence"=>q with { SequenceNumber=null },
            "order"=>Quote(0),
            "partial"=>q with {AskLevels=[],DataQuality=MarketDepthQuality.PARTIAL},
            "session"=>q with {ExchangeTimestampUtc=T.AddDays(1),ReceivedTimestampUtc=T.AddDays(1)},
            _=>q with {ExchangeTimestampUtc=T.AddSeconds(4)}
        });
        Assert.Null(r.View.Latest);
        Assert.Empty(r.View.ActiveEvents);
        Assert.True(r.View.Status.Diagnostics.Discontinuities>0);
    }

    private static BelMarketDepthService LiquidityPipeline(Clock clock,LiquidityOptions o,int capacity=10000)
    {
        var depth=new MarketDepthOptions{Enabled=true,ChannelCapacity=capacity};
        return new(depth,new(),clock,new InMemoryMarketDepthSnapshotStore(),Calc,new(depth),
            Engine(FlowOptions),Detection(clock,o));
    }

    [Fact]
    public async Task OrderedPipelineThrottlesOnlyUiAndResetsOnReconnect()
    {
        var clock=new Clock();
        var o=new LiquidityOptions{Enabled=true,EnableSignalR=true};
        var hub=new HubCapture();
        using var service=LiquidityPipeline(clock,o);
        using var sender=new BelLiquidityPublisher(service,o,hub,clock,NullLogger<BelLiquidityPublisher>.Instance);
        var api=new BelLiquidityController(service);
        await service.StartAsync(default);
        service.Connected("123");
        foreach(var seq in new[]{1,2,2,1,3}) service.TrySubmit(Packet(seq),T);
        await WaitFor(()=>api.Status().Diagnostics.Processed==3);
        Assert.Equal(3,api.Latest().Latest!.Snapshot.SequenceNumber);
        await sender.PublishDueAsync(default);
        service.TrySubmit(Packet(4),T);
        await WaitFor(()=>api.Status().Diagnostics.Processed==4);
        await sender.PublishDueAsync(default);
        Assert.Single(hub.Events,"BelLiquidityUpdated");
        clock.Now=T.AddSeconds(1);
        await sender.PublishDueAsync(default);
        Assert.Equal(2,hub.Events.Count(x=>x=="BelLiquidityUpdated"));
        service.Disconnected();
        service.Connected("123");
        service.TrySubmit(Packet(1,clock.Now),clock.Now);
        await WaitFor(()=>api.Status().Diagnostics.Processed==5);
        Assert.Null(api.Latest().Latest);
        Assert.Empty(api.Events().ActiveEvents);
        await service.StopAsync(default);
    }

    [Fact]
    public async Task LiquidityQueueLossAndDisabledContract()
    {
        using var off=LiquidityPipeline(new(),new());
        Assert.Equal("DISABLED",off.ReadLiquidity().Status.CollectorStatus);
        Assert.Null(off.ReadLiquidity().Latest);
        Assert.Throws<InvalidOperationException>(()=>new LiquidityOptions{HighDropPercent=5}.Validate());
        using var service=LiquidityPipeline(new(),Liquid,1);
        service.Connected("123");
        Assert.True(service.TrySubmit(Packet(1),T));
        Assert.False(service.TrySubmit(Packet(2),T));
        Assert.Equal(1,service.ReadLiquidity().Status.Diagnostics.QueueDrops);
        Assert.Null(service.ReadLiquidity().Latest);
        await service.StartAsync(default);
        await service.StopAsync(default);
    }
}
