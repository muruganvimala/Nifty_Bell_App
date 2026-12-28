using System.Text.Json;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    [Theory]
    [InlineData("Historical")]
    [InlineData("Replay")]
    public void ObservationModesFailClosed(string mode)
    {
        ConfigurationManager c=new();
        c["Observation:Mode"]=mode;
        c["SmartApi:HostedCollectorEnabled"]="true";
        c["MarketData:AngelOne:LiveCollectorEnabled"]="true";
        c["BelV2:Archive:Enabled"]="true";
        Assert.False(ObservationProfile.Bind(c,T).Live);
        foreach(var key in new[]{"SmartApi:HostedCollectorEnabled","MarketData:AngelOne:LiveCollectorEnabled",
            "Bel:LiveEnabled","BelV2:Archive:Enabled","BelV2:Derivatives:Enabled","BelV2:MarketDepth:Enabled"})
            Assert.False(c.GetValue<bool>(key));
    }
    [Fact]
    public void ProspectiveIsExplicitAndSessionBounded()
    {
        ConfigurationManager c=new();
        c["Observation:Mode"]="LiveObservation";
        c["Observation:RegularSession"]="2026-12-21";
        foreach(var k in new[]{"PersistenceApproved","PreflightPassed","Depth","Prospective"}) c["Observation:"+k]="true";
        Assert.Throws<ArgumentException>(()=>ObservationProfile.Bind(c,T));
        c["Observation:Archive"]="true";
        ObservationProfile.Bind(c,T);
        foreach(var k in new[]{"Decisions:Observe","Features:Archive","Features:Live","Traps:Live","MarketRegime:Live","Movements:Live","Recovery:Live"})
            Assert.True(c.GetValue<bool>("BelV2:"+k));
        Assert.All(NseMcpApi.Hubs.BelDecisionWorker.FrozenTargets,t=>Assert.True(BelSignalDecisionService.Known(new(t))));
        var day=NseCalendar.Date(T);
        var signals=new ObservationSignals{Session=day};
        var open=NseCalendar.Open(day);
        Assert.False(signals.InWindow(open.AddSeconds(-1)));
        Assert.True(signals.InWindow(open));
        Assert.False(signals.InWindow(open.AddMinutes(375)));
        Assert.False(signals.InWindow(open.AddDays(1)));
    }
    [Fact]
    public void ObservationGates()
    {
        ConfigurationManager c=new();
        c["Observation:Mode"]="LiveObservation";
        Assert.Throws<InvalidOperationException>(()=>ObservationProfile.Bind(c,T));
        c["Observation:RegularSession"]="2026-12-21";
        foreach(var key in new[]{"PersistenceApproved","PreflightPassed","Depth","Options"}) c["Observation:"+key]="true";
        var p=ObservationProfile.Bind(c,T);
        Assert.True(p.Live && p.Depth && p.Options && !p.Futures && !p.Archive);
        Assert.False(c.GetValue<bool>("BelV2:Derivatives:EnableGreeks"));
        Assert.Throws<InvalidOperationException>(()=>ObservationProfile.Bind(c,T.AddDays(1)));
    }
    [Fact]
    public void ObservationFreshnessAndSession()
    {
        var metrics=new ObservationSignals{Session=NseCalendar.Date(T)};
        Assert.True(metrics.InWindow(T));
        Assert.False(metrics.InWindow(T.AddHours(7)));
        metrics.Bel.State("CONNECTED",T);
        metrics.Bel.Tick(T);
        Assert.True(metrics.Bel.Read(T).Fresh);
        Assert.False(metrics.Bel.Read(T.AddSeconds(31)).Fresh);
        Assert.Equal("DEGRADED",ObservationMonitor.Classify(true,true,true,false));
        Assert.Equal("MARKET_CLOSED",ObservationMonitor.Classify(true,true,false,false));
        Assert.Equal("HEALTHY",ObservationMonitor.Classify(true,false,false,false));
        metrics.Bel.State("DISCONNECTED",T.AddSeconds(40));
        Assert.Equal(40,metrics.Bel.Read(T.AddMinutes(1)).ConnectedSeconds);
    }
    [Fact]
    public void ObservationSchedulingAndCoverage()
    {
        using var provider=new ServiceCollection().BuildServiceProvider();
        var clock=new Clock();
        using var q=new BelObservationSchedule(new(),clock,new(),provider.GetRequiredService<IServiceScopeFactory>());
        MarketCandle C(int i,bool final=true,decimal? volume=10)=>new("BEL",CandleInterval.FiveMinutes,
            T.AddMinutes(i),100,101,99,100,volume,final,CandleDataQuality.Complete);
        Assert.False(q.Submit(C(0)));
        Assert.False(q.Submit(C(-5,false)));
        Assert.False(q.Submit(C(-5,true,null)));
        Assert.False(q.Submit(C(-10)));
        Assert.True(q.Submit(C(-5)));
        Assert.False(q.Submit(C(-5)));
        var counts=ObservationReport.Coverage(NseCalendar.Date(T),T,[C(-5),C(0)]);
        var b=counts.Single(x=>x.Symbol=="BEL" && x.Minutes==5);
        Assert.Equal(1,b.Valid);
        Assert.Equal(11,b.MissingStartsUtc.Length);
    }
    [Fact]
    public void ObservationOutcomesRequireCompleteFuture()
    {
        var p=new PaperInputs(100,"STRONG_FALL_WARNING","NO_TRADE",8,1,1,6,100,101,102,32,1,2,
            "Flat","Flat","Flat","Valid",.2,.3,null,null,"NO_TRADE","NO_TRADE",null);
        BelPaperSignal s=new(){Inputs=p,TimestampUtc=T,RecordedUtc=T.AddSeconds(5),SignalType="STRONG_FALL_WARNING"};
        var bars=Enumerable.Range(-1,11).Select(i=>new MarketCandle("BEL",CandleInterval.OneMinute,
            T.AddMinutes(i),100,101,97,i<0?100:99,20,true,CandleDataQuality.Observed)).ToArray();
        ResearchOutcome[] Eval(int min,MarketCandle[] rows)=>ObservationReport.Evaluate(NseCalendar.Date(T),T.AddMinutes(min),rows,[s],[]);
        Assert.Equal(0,Eval(2,bars)[0].Evaluated);
        Assert.Equal(1,Eval(3,bars)[0].MissedWindows);
        Assert.Equal(1,Eval(5,bars)[1].DistinctMovements);
        Assert.Equal(1,Eval(10,bars)[2].CorrectWarnings);
        Assert.Equal(0,Eval(10,bars.Where(x=>x.StartUtc!=T).ToArray())[2].Evaluated);
    }

    private sealed class BlockedWriter : IParquetArchiveWriter
    {
        public readonly TaskCompletionSource Entered=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ArchivePart> WriteAsync(string directory,string file,ArchiveRow[] rows,CancellationToken ct)
        {
            Entered.TrySetResult();
            await Task.Delay(Timeout.Infinite,ct);
            throw new InvalidOperationException();
        }
    }
    [Fact]
    public async Task ObservationDrainTimeout()
    {
        var o=Temporary();o.DrainSeconds=1;o.BatchSize=1;
        using var h=new Harness(o);
        var blocked=new BlockedWriter();
        using var worker=new ParquetArchiveBackgroundWorker(o,h.Archive,h.Store,blocked,h.Recovery);
        await worker.StartAsync(default);
        await h.Archive.AppendAsync(Quote(0),default);
        await blocked.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var sw=Stopwatch.StartNew();
        await worker.StopAsync(default);
        await WaitFor(()=>h.Archive.Health().Failed==1);
        Assert.True(sw.Elapsed.TotalSeconds<4);
        Assert.Equal("DEGRADED",h.Archive.Health().WriterStatus);
        _output.WriteLine($"OBS-DRAIN elapsed={sw.Elapsed.TotalSeconds:F2}s failed={h.Archive.Health().Failed}");
    }

    private sealed class Lifetime:IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted=>default;
        public CancellationToken ApplicationStopping=>default;
        public CancellationToken ApplicationStopped=>default;
        public void StopApplication(){}
    }
    [Fact]
    public async Task ObservationSyntheticSessionReport()
    {
        using var h=new Harness();
        var clock=new Clock();
        var day=NseCalendar.Date(T);
        var signals=new ObservationSignals{Session=day};
        var services=new ServiceCollection();
        var name=Guid.NewGuid().ToString();
        services.AddDbContext<MarketDataDbContext>(x=>x.UseInMemoryDatabase(name));
        using var sp=services.BuildServiceProvider();
        using var scope=sp.CreateScope();
        var db=scope.ServiceProvider.GetRequiredService<MarketDataDbContext>();
        var processor=new MarketTickProcessor(new OneMinuteAggregator(calendar:new(),symbol:"BEL"),new FiveMinuteAggregator());
        for(int i=0;i<5;i++)
        {
            var at=T.AddMinutes(i);
            processor.Process(new("BEL",at,410,10,"a"+i,2*i+1),at);
            processor.Process(new("BEL",at.AddSeconds(1),411,12,"b"+i,2*i+2),at.AddSeconds(1));
            db.Candles.AddRange(processor.FinalizeDue(at.AddSeconds(63)).FinalizedCandles);
        }
        await db.SaveChangesAsync();
        Assert.Equal(6,db.Candles.Count());
        var opts=new MarketDepthOptions{Enabled=true};
        using var depth=new BelMarketDepthService(opts,new(),clock,new InMemoryMarketDepthSnapshotStore(),Calc,
            new(opts),Engine(FlowOptions),Detection(clock,Liquid),h.Archive);
        var o=new DerivativeOptions();
        using var derivatives=new BelDerivativesService(o,Resolver6(o),new(),clock,new BelFuturesService(o),
            new BelOptionsChainService(o),h.Archive);
        var folder=Path.Combine(h.Options.RootPath,"reports");
        var profile=new ObservationProfile("LiveObservation",day,true,false,false,true,folder,null);
        using var monitor=new ObservationMonitor(profile,signals,new(),sp.GetRequiredService<IServiceScopeFactory>(),
            clock,new Lifetime(),depth,derivatives,h.Archive,h.Options,NullLogger<ObservationMonitor>.Instance);
        await h.Worker.StartAsync(default);await depth.StartAsync(default);depth.Connected("123");
        for(int i=1;i<=100;i++) Assert.True(depth.TrySubmit(Packet(i),T));
        await WaitFor(()=>depth.Read(false).Status.Accepted==100);
        await depth.StopAsync(default);
        await h.Worker.StopAsync(default);
        clock.Now=T.AddMinutes(6);
        await monitor.StopAsync(default);
        using var doc=JsonDocument.Parse(await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(folder,"*.json"))));
        var system=doc.RootElement.GetProperty("System");
        Assert.True(system.GetProperty("PartialSession").GetBoolean());
        Assert.Equal(5,system.GetProperty("Coverage")[0].GetProperty("Valid").GetInt32());
        Assert.True(system.GetProperty("Archive").GetProperty("Written").GetInt64()>=100);
        Assert.Equal(0,h.Archive.Health().Pending);
        Assert.False(Directory.Exists(Path.Combine(h.Options.RootPath,"live")));
    }
}
