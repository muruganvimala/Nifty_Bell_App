using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Hubs;
using NseMcpApi.Controllers;
using NseMcpApi;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static MovementInputs?[] Inputs8(MarketCandle[] bars,int count=90)=>
        BelMovementService.Calculate(Calc7(bars,count),bars,null,[]);

    [Theory]
    [InlineData(-1,"FALL_CONFIRMED","SupportBreakdown")]
    [InlineData(1,"RISE_CONFIRMED","ResistanceBreakout")]
    public void MovementSpike(int side,string stage,string trigger)
    {
        var bars=Series7(0);
        bars[^1]=new("BEL",CandleInterval.OneMinute,bars[^1].StartUtc,400,403,397,400+side*2,800,true,CandleDataQuality.Complete);
        var x=Inputs8(bars)[^1]!;
        MovementCalculator calc=side>0?new BelSuddenRiseCalculator(new()):new BelSuddenFallCalculator(new());
        var s=calc.Score(x,null);
        Assert.Equal(stage,s.Stage);
        Assert.Contains(trigger,s.Triggered);
        Assert.Contains("VolumeSurge",s.Triggered);
        Assert.True(x.Indicators.Expansion>2);
        Assert.Null(x.Advanced);
        Assert.Null(x.ClockVolume);
    }

    [Fact]
    public void MovementPrefixAndSession()
    {
        var b=Series7(0);
        var all=Inputs8(b);
        Assert.Equal("NORMAL",new BelSuddenFallCalculator(new()).Score(all[^1],null).Stage);
        Assert.Null(all[49]);
        Assert.Equal(JsonSerializer.Serialize(all[..66]),JsonSerializer.Serialize(Inputs8(b[..66],66)));
        Assert.Null(Inputs8(b[1..])[^1]);
        Assert.Null(Inputs8(b.Where((_,i)=>i!=65).ToArray())[^1]);
        var stale=new DerivativeView(T.AddMinutes(-1),null,null!,[],null!);
        Assert.Null(BelMovementService.Fresh(new(null,stale),T,5)!.Derivatives);
        var r=Calc7(b);
        Assert.Equal(r[^1].Transitions,all[^1]!.Transitions);
        var tracker=new BelRegimeTransitionService(new());
        var flat=new RegimeState("SIDEWAYS","LOW_VOLATILITY","RANGE_COMPRESSION");
        var trending=flat with {Trend="WEAK_DOWNTREND"};
        tracker.Observe(T,flat,[]);tracker.Observe(T.AddMinutes(1),flat,[]);
        tracker.Observe(T.AddMinutes(2),trending,[]);
        var changes=tracker.Observe(T.AddMinutes(3),trending,[]).Changes;
        r[^1]=r[^1] with {Transitions=changes};
        Assert.Equal("SIDEWAYS_TO_DOWNTREND",Assert.Single(BelMovementService.Calculate(r,b,null,[])[^1]!.Transitions).Name);
        Assert.Throws<ArgumentException>(()=>new MovementOptions{Confirm=.0001m}.Validate());
    }

    [Fact]
    public void MovementLifecycle()
    {
        var x=Inputs8(Series7(0))[^1]!;
        var f=x.Indicators with {R1=-.0002m,R3=-.0004m,VwapDistance=-.0001m,VwapSlope=-.1m,
            RelativeVolume=3,SupportDistance=.01m};
        var a=x with {Indicators=f,Acceleration=-.001m,VolumeChange=500};
        var tracker=new BelSuddenFallV2Service(new(new()));
        Assert.Equal("WATCH",tracker.Observe(T,T,a,null).EventState);
        var warn=tracker.Observe(T.AddMinutes(1),T.AddSeconds(65),a,null);
        Assert.Equal("WARNING",warn.EventState);
        Assert.Equal(T.AddSeconds(65),warn.WarningCreatedUtc);
        Assert.Throws<ArgumentException>(()=>tracker.Observe(T,T,a,null));
        var active=tracker.Observe(T.AddMinutes(2),T.AddMinutes(2),a with {Indicators=f with {R1=-.002m}},null);
        Assert.Equal("ACTIVE",active.EventState);
        var done=tracker.Observe(T.AddMinutes(3),T.AddMinutes(3),a with {Indicators=f with {R3=-.004m}},null);
        Assert.Equal("CONFIRMED",done.EventState);
        Assert.Equal(warn.EventId,done.EventId);
        Assert.Equal("RESOLVED",tracker.Observe(T.AddMinutes(4),T.AddMinutes(4),x,null).EventState);
        Assert.Null(tracker.Observe(T.AddDays(1),T.AddDays(1),null,"WARMUP").WarningCreatedUtc);
    }

    [Fact]
    public async Task MovementApiHubArchive()
    {
        var o=new MovementOptions{Live=true,SignalR=true};
        var hub=new HubCapture();
        using var h=new Harness();
        var publisher=new BelMovementPublisher(o,new(){Live=true},new Clock(),hub,h.Archive,new(o),new(o));
        var controller=new BelMovementController(null!,o,new ObservationProfile("LiveObservation",
            NseCalendar.Date(T),false,false,false,false,"",null),publisher);
        Assert.Empty(await controller.History(null,default));
        Assert.Contains("UNAVAILABLE",JsonSerializer.Serialize(await controller.Fall(null,default)));
        Assert.Contains("UNAVAILABLE",JsonSerializer.Serialize(await controller.Rise(null,default)));
        var x=Inputs8(Series7(0),60)[^1]!;
        var s=new BelSuddenFallCalculator(o).Score(x,null) with {EventState="WARNING",Changed=true,
            EventId="isolated",WarningCreatedUtc=T,Stage="EARLY_FALL_WARNING",Score=5};
        var r=new MovementRow(T,T,T,"synthetic","VALID",null,new(),x,s,new BelSuddenRiseCalculator(o).Score(x,null));
        await publisher.Publish(r,default);
        await publisher.Publish(r,default);
        Assert.Single(hub.Events,"BelSuddenFallWarning");
        await h.Worker.StartAsync(default);
        foreach(var packet in BelMovementPublisher.Packets(r,"fixture8")) Assert.True(h.Archive.TryAppend(packet));
        await h.Worker.StopAsync(default);
        var files=h.Store.Scan().ToArray();
        Assert.Equal(3,files.Length);
        foreach(var (dir,m) in files)
        {
            Assert.Equal(MovementRow.Version,m.FeatureVersion);
            var rows=await h.Files.ReadAsync(dir,m,m.Files[0],default);
            Assert.All(rows,x=>Assert.True(x.IsSynthetic && x is RegimeRow));
        }
        _output.WriteLine("MOVEMENT-ROOT "+h.Options.RootPath);
    }
}
