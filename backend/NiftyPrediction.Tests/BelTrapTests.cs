using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static MovementRow Bar10(int i,int sign,decimal move,decimal wick=0)
    {
        decimal price=400+sign*move;
        var m=Minute9(i,price);
        var x=m.Features!;
        var r=x.Indicators with {RelativeVolume=2,Ema9=400+sign,Ema20=400,VwapDistance=.01m*sign,R3=.002m*sign,
            Context=new(T,[],null,null,null)};
        return m with {Features=x with {Indicators=r,PriorAtr=.4m,Body=sign*.1m,UpperWick=sign>0?wick:0,
            LowerWick=sign<0?wick:0,ClosePosition=sign>0?.9m:.1m,
            Levels=new(410,390,sign>0?400:405,sign<0?400:395,400,i==0?500:300)}};
    }
    private static TrapObservation Read10(BelBreakoutTrapService s,MovementRow m)=>
        s.Observe(m,m.DecisionUtc).Events.Single(e=>e.Mode=="Percent");

    [Theory]
    [InlineData(1,"GENUINE_BREAKOUT_CONFIRMED")]
    [InlineData(-1,"GENUINE_BREAKDOWN_CONFIRMED")]
    public void TrapContinuation(int sign,string state)
    {
        var s=new BelBreakoutTrapService(new(),new());
        var a=Read10(s,Bar10(0,sign,.4m));
        Assert.EndsWith("_CANDIDATE",a.State);
        Assert.Null(a.WarningUtc);
        var later=Bar10(1,sign,.7m);
        var b=Read10(s,later with {Features=later.Features! with {Levels=new(430,370,420,380,400,100)}});
        Assert.Equal(state,b.State);
        Assert.Equal(T.AddMinutes(1),b.ConfirmationUtc);
        Assert.Equal(400,b.Level);
        Assert.Equal(a.EventId,b.EventId);
        Assert.Null(a.ConfirmationUtc);
        Assert.Empty(s.Observe(Bar10(2,sign,.8m),T.AddMinutes(2)).Events);
    }
    [Theory]
    [InlineData(1,"BULL_TRAP_CONFIRMED")]
    [InlineData(-1,"BEAR_TRAP_CONFIRMED")]
    public void TrapFailedRetest(int sign,string state)
    {
        var s=new BelBreakoutTrapService(new(),new());
        var a=Read10(s,Bar10(0,sign,.4m));
        var old=JsonSerializer.Serialize(a);
        var b=Read10(s,Bar10(1,sign,-.2m,.3m));
        Assert.EndsWith("_RISK",b.State);
        Assert.Equal(T.AddMinutes(1),b.RetestUtc);
        Assert.Equal(b.RetestUtc,b.WarningUtc);
        Assert.Null(b.ConfirmationUtc);
        var c=Read10(s,Bar10(2,sign,-.7m));
        Assert.Equal(state,c.State);
        Assert.Equal("FAILED_RETEST",c.Reason);
        Assert.Equal(T.AddMinutes(2),c.InvalidationUtc);
        Assert.Equal(b.WarningUtc,c.WarningUtc);
        Assert.Equal(old,JsonSerializer.Serialize(a));
        var replay=new BelBreakoutTrapService(new(),new());
        Read10(replay,Bar10(0,sign,.4m));
        Assert.Equal(JsonSerializer.Serialize(b),JsonSerializer.Serialize(Read10(replay,Bar10(1,sign,-.2m,.3m))));
    }
    [Fact]
    public void TrapGapsAndClocks()
    {
        var s=new BelBreakoutTrapService(new(),new());
        var m=Bar10(0,1,.4m);
        var stale=new MicroContext(T.AddMinutes(-1),T,.9m,null,null);
        var a=Read10(s,m with {Features=m.Features! with {Advanced=new(stale,null)}});
        Assert.Null(a.Current.Obi5);
        Assert.Null(a.Current.FuturesPositioning);
        Assert.Throws<ArgumentException>(()=>s.Observe(m,T));
        var next=Bar10(1440,1,.7m);
        var gap=s.Observe(next,next.DecisionUtc);
        Assert.Equal("UNAVAILABLE",gap.Status);
        Assert.All(gap.Events,x=>Assert.NotNull(x.InvalidationUtc));
        var missing=Bar10(1441,1,.7m) with {Features=null,MissingReason="WARMUP"};
        Assert.Equal("INSUFFICIENT_DATA",s.Observe(missing,missing.DecisionUtc).Status);
        var late=Bar10(1442,1,.5m);
        Assert.Equal("STALE",s.Observe(late,late.DecisionUtc.AddSeconds(90)).MissingReason);
    }
    [Fact]
    public void TrapLevelsAndExpiry()
    {
        var s=new BelBreakoutTrapService(new(){ExpiryMinutes=2},new());
        var m=Bar10(0,1,.5m);
        var x=m.Features! with {Levels=new(400.1m,390,400,390,400,100)};
        Assert.Equal("Opening",Read10(s,m with {Features=x}).LevelType);
        Assert.Equal("PreviousSession",Read10(new(new(),new()),m with {Features=x with {PreviousHigh=400.2m}}).LevelType);
        Assert.Null(Read10(s,Bar10(1,1,0)).ConfirmationUtc);
        Assert.Equal("EXPIRED",Read10(s,Bar10(2,1,0)).Reason);
        Assert.Throws<ArgumentException>(()=>new TrapOptions{Persistence=1}.Validate());
    }
    [Fact]
    public async Task TrapArchiveAndNotifications()
    {
        using var h=new Harness();
        var clock=new Clock();
        var hub=new HubCapture();
        var pub=new BelTrapPublisher(new(){Live=true,Archive=true,SignalR=true},new(),clock,hub,h.Archive);
        await h.Worker.StartAsync(default);
        foreach(var m in new[]{Bar10(0,1,.4m),Bar10(1,1,-.2m,.3m),Bar10(2,1,-.7m)})
        {
            clock.Now=m.DecisionUtc;
            await pub.Process(m,"fixture10",default);
            await pub.Process(m,"fixture10",default);
        }
        await h.Worker.StopAsync(default);
        Assert.Equal(3,pub.History().Length);
        Assert.Equal(2,hub.Events.Count(x=>x=="BelTrapRisk"));
        Assert.Equal(2,hub.Events.Count(x=>x=="BelTrapConfirmed"));
        Assert.Equal(0,pub.Drops);
        var files=h.Store.Scan().ToArray();
        Assert.Equal(2,files.Length);
        foreach(var (dir,m) in files)
        {
            Assert.Equal(TrapRow.Version,m.FeatureVersion);
            Assert.All(await h.Files.ReadAsync(dir,m,m.Files[0],default),r=>Assert.True(r.IsSynthetic));
        }
        _output.WriteLine("TRAP-ROOT "+h.Options.RootPath);
    }
}
