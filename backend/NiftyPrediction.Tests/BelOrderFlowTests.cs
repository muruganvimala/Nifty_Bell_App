using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Controllers;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

// Reuse the parser fixtures, deterministic clock and SignalR capture from Phase 3.
public sealed partial class BelDepthTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;
    public BelDepthTests(Xunit.Abstractions.ITestOutputHelper output) => _output=output;

    [Fact]
    public void OrderFlowHasNoEfSchemaChanges()
    {
        using var db=new MarketDataDesignTimeFactory().CreateDbContext([]);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private sealed class TimedEngine(IBelOrderFlowService engine) : IBelOrderFlowService
    {
        public readonly List<double> Latencies=[];
        public void Accept(MarketDepthSnapshot book)
        {
            long start=Stopwatch.GetTimestamp();
            engine.Accept(book);
            Latencies.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        }
        public void Reset(string reason)=>engine.Reset(reason);
        public FlowView Read(BelDepthStatus depth)=>engine.Read(depth);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1000)]
    public async Task SyntheticFlowBenchmark(int rate)
    {
        int count=rate*3;
        var timed=new TimedEngine(Engine(FlowOptions));
        var options=new MarketDepthOptions{Enabled=true};
        var clock=new Clock();
        using var service=new BelMarketDepthService(options,new(),clock,
            new InMemoryMarketDepthSnapshotStore(),Calc,new(options),timed);
        await service.StartAsync(default);
        service.Connected("123");
        long before=GC.GetTotalAllocatedBytes(true);
        var sw=Stopwatch.StartNew();
        for(int i=0;i<count;i++)
        {
            var delay=TimeSpan.FromSeconds(i/(double)rate)-sw.Elapsed;
            if(delay.TotalMilliseconds>=1) await Task.Delay(delay);
            var at=T.AddMilliseconds(i*1000/rate);
            clock.Now=at;
            var frame=Packet(i+1,at);
            Set(frame,149,50+i%11);
            Set(frame,249,20+i%7);
            Assert.True(service.TrySubmit(frame,at));
        }
        await WaitFor(()=>service.ReadFlow().Status.Diagnostics.AcceptedSnapshots==count);
        sw.Stop();
        long bytes=GC.GetTotalAllocatedBytes(true)-before;
        var d=service.ReadFlow().Status.Diagnostics;
        Assert.Equal(count-1,d.Comparisons);
        Assert.Equal(0,d.DroppedPackets);
        Assert.Equal(0,d.ProcessingErrors);
        timed.Latencies.Sort();
        _output.WriteLine($"OFI-BENCH target={rate} n={count} throughput={count/sw.Elapsed.TotalSeconds:F1} avgUs={timed.Latencies.Average():F2} p95Us={timed.Latencies[(int)Math.Ceiling(.95*count)-1]:F2} allocatedMiB={bytes/1048576d:F2} workingMiB={Environment.WorkingSet/1048576d:F2} dropped={d.DroppedPackets} errors={d.ProcessingErrors}");
        await service.StopAsync(default);
    }
    private static readonly OrderFlowOptions FlowOptions=new() { Enabled=true };
    private static readonly OrderFlowImbalanceCalculator Ofi=new(FlowOptions);
    private static BelOrderFlowService Engine(OrderFlowOptions o) =>
        new(o,new OrderFlowImbalanceCalculator(o),new OrderFlowStatisticsService(o),new(o));

    private static MarketDepthSnapshot Quote(int i, long b=1000, long a=1200,
        decimal bid=100m, decimal ask=100.05m)
    {
        var book=Book();
        var time=T.AddSeconds(i);
        return book with
        {
            SequenceNumber=i+1, ExchangeTimestampUtc=time, ReceivedTimestampUtc=time,
            BidLevels=book.BidLevels.Select((l,k)=>l with {Price=bid-k*.05m,Quantity=k==0?b:100}).ToArray(),
            AskLevels=book.AskLevels.Select((l,k)=>l with {Price=ask+k*.05m,Quantity=k==0?a:100}).ToArray()
        };
    }
    private static readonly BelDepthStatus Receiving=new("BEL","RECEIVING",MarketDepthQuality.VALID,
        "NEUTRAL",0,0,0,0,0,0,0,MarketDepthQuality.VALID,new Dictionary<string,long>(),0);

    [Theory]
    [InlineData(10000,1400,10005,900,400,-300,700)]
    [InlineData(9995,800,10000,1500,-1000,1500,-2500)]
    [InlineData(10000,1010,10005,1200,10,0,10)]
    [InlineData(10000,990,10005,1200,-10,0,-10)]
    [InlineData(10000,1000,10005,1210,0,10,-10)]
    [InlineData(10000,1000,10005,1190,0,-10,10)]
    [InlineData(10001,800,10005,1200,800,0,800)]
    [InlineData(9999,800,10005,1200,-1000,0,-1000)]
    [InlineData(10000,1000,10004,900,0,900,-900)]
    [InlineData(10000,1000,10006,900,0,-1200,1200)]
    [InlineData(10000,1000,10005,1200,0,0,0)]
    public void PriceAwareFlow(int bid,int b,int ask,int a,int demand,int supply,int raw)
    {
        var result=Ofi.Calculate(Quote(0),Quote(1,b,a,bid/100m,ask/100m));
        Assert.Equal(demand,result.BidContribution);
        Assert.Equal(supply,result.AskContribution);
        Assert.Equal(raw,result.RawOfi);
    }

    [Fact]
    public void MatchPriceAcrossRanksAndExcludeCutoff()
    {
        var r=Ofi.Calculate(Quote(0),Quote(1,800,1200,100.01m));
        Assert.Equal(5,r.TopFive.NewPrices);
        Assert.Equal(1,r.TopFive.BoundaryExits);
        Assert.Equal(4,r.TopFive.DisappearedPrices);
        var old=Quote(0,100);
        var shifted=Quote(1,800,1200,100.05m,100.10m);
        var shift=Ofi.Calculate(old,shifted);
        Assert.Equal(3,shift.TopThree.ChangedQueues+shift.TopThree.NewPrices+shift.TopThree.DisappearedPrices);
        Assert.Equal(1,shift.TopFive.BoundaryEntries);
        Assert.Equal(1,shift.TopFive.BoundaryExits);
        Assert.Equal(900,shift.TopFive.Net);
        Assert.Equal(900,shift.TopThree.WeightedNet);
    }

    [Fact]
    public void CausalNormalizationZAndAcceleration()
    {
        var engine=Engine(FlowOptions);
        engine.Accept(Quote(0));
        Assert.Null(engine.Read(Receiving).Latest);
        engine.Accept(Quote(1,1100));
        Assert.Equal(100m/2200,engine.Read(Receiving).Latest!.NormalizedOfi);
        engine.Accept(Quote(2,1300));
        engine.Accept(Quote(3,1700));
        var view=engine.Read(Receiving);
        Assert.Equal(6,view.Statistics.Count);
        var w=view.Statistics[0];
        Assert.Equal(5,w.ZScore!.Value,6);
        Assert.Equal(1,w.SignedFlowRatio);
        Assert.Equal(700,w.RawSum);
        Assert.Equal(150,w.SlopePerSecond!.Value,6);
        Assert.Equal(100,w.Acceleration);
        Assert.Equal(700,view.Latest!.CumulativeOfi);
        Assert.Equal(OrderFlowClassification.INSUFFICIENT_DATA,view.Status.Classification);
        engine.Accept(Quote(4,1800));
        Assert.Contains("FLAT_POSITIVE_FLOW",engine.Read(Receiving).Latest!.Dynamics.DivergenceCandidates);
    }

    [Fact]
    public void ZeroFlowAndZeroDepthAreUnavailable()
    {
        var stats=new OrderFlowStatisticsService(FlowOptions);
        var f=Ofi.Calculate(Quote(0),Quote(1));
        var w=stats.Add(T,f,0,null)[0];
        Assert.Null(w.NormalizedOfi);
        Assert.Null(w.SignedFlowRatio);
        Assert.Null(w.ZScore);
    }

    [Fact]
    public void WindowExpiryCoverageAndBoundedCapacity()
    {
        var o=new OrderFlowOptions{MinimumObservations=2,MaxObservationsPerWindow=3};
        var stats=new OrderFlowStatisticsService(o);
        var f=Ofi.Calculate(Quote(0),Quote(1,1100));
        for(int i=0;i<3;i++) stats.Add(T.AddSeconds(i),f,2200,null);
        var w=stats.Add(T.AddSeconds(3),f,2200,null)[0];
        Assert.Equal("CAPACITY_EVICTION",w.MissingReason);
        var after=stats.Add(T.AddSeconds(9),f,2200,null);
        Assert.Equal(1,after[0].ObservationCount);
        Assert.Equal(3,after[1].ObservationCount);
        Assert.Equal("SAMPLE_COUNT",after[0].MissingReason);
    }

    [Fact]
    public void ClassifyOnlyAfterCoverageAndDetectReversal()
    {
        var engine=Engine(new(){Enabled=true,MinimumObservations=3});
        for(int i=0;i<=5;i++) engine.Accept(Quote(i,1000+10*i));
        Assert.Equal(OrderFlowClassification.STRONG_BUY_FLOW,engine.Read(Receiving).Status.Classification);
        engine.Accept(Quote(6,1049));
        var result=engine.Read(Receiving);
        Assert.Equal(OrderFlowClassification.FLOW_REVERSAL_DOWN,result.Status.Classification);
        Assert.Contains("LATEST_OPPOSES_WINDOW",result.Status.ConflictingMeasurements);
    }

    [Fact]
    public void IrregularRatesAndDivergence()
    {
        var service=new BelOrderFlowAccelerationService(FlowOptions);
        service.Add(Quote(0),Quote(1),10);
        var next=service.Add(Quote(1),Quote(3,bid:100.01m),4);
        Assert.Equal(-3,next.Rate);
        Assert.Contains("PRICE_UP_FLOW_DETERIORATING",next.DivergenceCandidates);
        var last=service.Add(Quote(3,bid:100.01m),Quote(4),7);
        Assert.Equal(4,last.Acceleration);
        Assert.Contains("PRICE_DOWN_FLOW_IMPROVING",last.DivergenceCandidates);
        Assert.Null(service.Add(Quote(4),Quote(4),9).Rate);
    }

    [Theory]
    [InlineData("partial")]
    [InlineData("locked")]
    [InlineData("sequence")]
    [InlineData("time")]
    [InlineData("session")]
    public void NeverBridgeDiscontinuity(string failure)
    {
        var engine=Engine(FlowOptions);
        engine.Accept(Quote(0));
        engine.Accept(Quote(1));
        var b=Quote(2);
        engine.Accept(failure switch
        {
            "partial"=>b with { AskLevels=[] },
            "locked"=>Quote(2,ask:100m),
            "sequence"=>b with { SequenceNumber=null },
            "time"=>b with { ReceivedTimestampUtc=T.AddSeconds(9) },
            _=>b with { ExchangeTimestampUtc=T.AddDays(1),ReceivedTimestampUtc=T.AddDays(1) }
        });
        Assert.Null(engine.Read(Receiving).Latest);
        Assert.Equal(1,engine.Read(Receiving).Status.Diagnostics.Resets);
    }

    [Fact]
    public void NonConsecutiveForwardSequencesRemainComparable()
    {
        var engine=Engine(FlowOptions);
        engine.Accept(Quote(0) with {SequenceNumber=896874});
        engine.Accept(Quote(1) with {SequenceNumber=897585});
        Assert.NotNull(engine.Read(Receiving).Latest);
        Assert.Equal(1,engine.Read(Receiving).Status.Diagnostics.Comparisons);
        Assert.Equal(0,engine.Read(Receiving).Status.Diagnostics.Resets);
    }

    [Fact]
    public void PreserveModeTwoAndHandleCounterCorrection()
    {
        var e=Engine(FlowOptions);
        e.Accept(Quote(0));
        e.Accept(Quote(1) with { CumulativeTradedVolume=950 });
        Assert.Null(e.Read(Receiving).Latest!.UnsignedVolumeChange);
        e.Accept(Quote(2) with { CumulativeTradedVolume=960 });
        var s=e.Read(Receiving).Latest!;
        Assert.Equal(10,s.UnsignedVolumeChange);
        Assert.Null(s.SignedVolumeDelta);
        Assert.Equal(TradeDirectionSource.UNKNOWN,s.DirectionSource);
        var decoder=new BelQuoteDecoder(new Dictionary<string,string>{{"123","BEL"}},T);
        Assert.Null(decoder.Decode(Packet(),T));
    }

    private static BelMarketDepthService Pipeline(Clock clock,OrderFlowOptions options,int capacity=64)
    {
        var depth=new MarketDepthOptions{Enabled=true,ChannelCapacity=capacity};
        return new(depth,new(),clock,new InMemoryMarketDepthSnapshotStore(),Calc,new(depth),Engine(options));
    }

    [Fact]
    public async Task SingleReaderComputesBeforeThrottlingAndRejectsStale()
    {
        var clock=new Clock();
        var hub=new HubCapture();
        var options=new OrderFlowOptions{Enabled=true,EnableSignalR=true};
        using var service=Pipeline(clock,options);
        using var sender=new BelOrderFlowPublisher(service,options,hub,clock,NullLogger<BelOrderFlowPublisher>.Instance);
        var api=new BelOrderFlowController(service);
        await service.StartAsync(default);
        service.Connected("123");
        foreach(int seq in new[]{7,8,8,7,9}) Assert.True(service.TrySubmit(Packet(seq),T));
        await WaitFor(()=>api.Status().Diagnostics.Comparisons==2);
        var d=api.Status().Diagnostics;
        Assert.Equal(1,d.Duplicates);
        Assert.Equal(1,d.OutOfOrder);
        Assert.Equal(2,api.Flow().Statistics[0].ObservationCount);
        await sender.PublishDueAsync(default);
        service.TrySubmit(Packet(10),T);
        await WaitFor(()=>api.Status().Diagnostics.Comparisons==3);
        await sender.PublishDueAsync(default);
        Assert.Single(hub.Events,"BelOrderFlowUpdated");
        clock.Now=T.AddSeconds(1);
        await sender.PublishDueAsync(default);
        Assert.Equal(2,hub.Events.Count(e=>e=="BelOrderFlowUpdated"));
        clock.Now=T.AddSeconds(4);
        Assert.Null(api.Latest().Latest);
        Assert.Equal(OrderFlowClassification.STALE,api.Status().Classification);
        service.Disconnected();
        service.Connected("123");
        service.TrySubmit(Packet(1,clock.Now),clock.Now);
        await WaitFor(()=>api.Status().DataQuality==OrderFlowQuality.BASELINE);
        Assert.Empty(api.Statistics().Statistics);
        await service.StopAsync(default);
    }

    [Fact]
    public async Task QueueOverflowInvalidatesBaseline()
    {
        using var service=Pipeline(new(),FlowOptions,1);
        service.Connected("123");
        Assert.True(service.TrySubmit(Packet(),T));
        Assert.False(service.TrySubmit(Packet(8),T));
        Assert.Null(service.ReadFlow().Latest);
        await service.StartAsync(default);
        await WaitFor(()=>service.TrySubmit(Packet(9),T));
        await WaitFor(()=>service.ReadFlow().Status.DataQuality==OrderFlowQuality.BASELINE);
        Assert.True(service.ReadFlow().Status.Diagnostics.DroppedPackets>=1);
        await service.StopAsync(default);
    }

    [Fact]
    public void DefaultsOffAndValidation()
    {
        using var service=Pipeline(new(),new());
        Assert.Equal("DISABLED",service.ReadFlow().Status.CollectorStatus);
        Assert.Throws<InvalidOperationException>(()=>new OrderFlowOptions{MinimumCoverage=double.NaN}.Validate());
        Assert.Throws<InvalidOperationException>(()=>new OrderFlowOptions{RollingWindowsSeconds=[5,5]}.Validate());
    }
}
