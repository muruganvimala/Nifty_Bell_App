using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi;
using NseMcpApi.Controllers;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static MovementInputs Template9=>Inputs8(Series7(0))[^1]!;
    private static MovementRow Minute9(int i,decimal close=400,bool bullish=false)
    {
        var t=T.AddMinutes(i);
        var x=Template9 with {Body=0,LowerWick=.1m,UpperWick=.1m,PriorAtr=.3m,
            Rsi=bullish?55:30,Indicators=Template9.Indicators with {Close=close,Ema9=close-(bullish?.2m:-.2m),
                Slope9=bullish?.1m:-.1m,R1=bullish?.0002m:-.0001m,R3=i==5?-.005m:.0001m,
                Context=new(t,[],"BULLISH","RISING","CONFIRMED")}};
        return new(t,t,t,"synthetic","VALID",null,new(),x,new BelSuddenFallCalculator(new()).Score(x,null),
            new BelSuddenRiseCalculator(new()).Score(x,null));
    }
    private static BelRecoveryDetectionService Engine9()=>new(new(),new(),new());
    private static RecoveryRow Feed9(BelRecoveryDetectionService service,int i,decimal close=400,bool bullish=false)
        =>service.Observe(Minute9(i,close,bullish),T.AddMinutes(i));
    private static BelRecoveryDetectionService Decline9()
    {
        var s=Engine9();
        for(int i=0;i<5;i++) Assert.Equal("INSUFFICIENT_DATA",Feed9(s,i).State);
        Assert.Equal("FALL_CONTINUATION",Feed9(s,5,397).State);
        return s;
    }

    [Fact]
    public void RecoveryBaseWarningAndConfirmation()
    {
        var s=Decline9();
        for(int i=6;i<9;i++) Feed9(s,i,397);
        Assert.Equal("BASE_FORMING",Feed9(s,9,397).State);
        var b=Feed9(s,10,397);
        Assert.Equal("BASE_CONFIRMED",b.State);
        Assert.Equal(T.AddMinutes(10),b.BaseConfirmedUtc);
        Assert.Null(b.Context!.PositiveOfi);
        Assert.Null(b.Context.ShortCovering);
        Assert.Null(Feed9(s,11,397.05m,true).WarningUtc);
        var w=Feed9(s,12,397.1m,true);
        Assert.Equal("EARLY_RECOVERY",w.State);
        Assert.Equal(T.AddMinutes(12),w.WarningUtc);
        Assert.Null(Feed9(s,13,398.5m,true).ConfirmedUtc);
        var c=Feed9(s,14,398.6m,true);
        Assert.Equal("RECOVERY_CONFIRMED",c.State);
        Assert.Equal(w.EventId,c.EventId);
        Assert.Equal(T.AddMinutes(14),c.ConfirmedUtc);
        Assert.Equal("FAILED_RECOVERY",Feed9(s,15,396).State);
        Assert.Null(Feed9(s,16,396).EventId);
    }
    [Fact]
    public void RecoveryReversalGapAndInvalidData()
    {
        var s=Decline9();
        Assert.Null(Feed9(s,6,398.5m,true).ConfirmedUtc);
        Assert.Equal("FALL_CONTINUATION",Feed9(s,7,396).State);
        Assert.Throws<ArgumentException>(()=>Feed9(s,7));
        Assert.Null(Feed9(s,9).EventId);
        Assert.Null(Feed9(s,1440).EventId);
        var late=s.Observe(Minute9(1441),T.AddMinutes(1442));
        Assert.Equal("STALE",late.MissingReason);
        Assert.Equal("UNAVAILABLE",s.Observe(Minute9(1442) with {Features=null},T.AddMinutes(1442)).State);
    }

    [Fact]
    public void RecoveryExpiresAndRestartsWithFreshHistory()
    {
        var s=new BelRecoveryDetectionService(new(){Lifetime=5},new(),new());
        for(int i=0;i<5;i++) Feed9(s,i);
        Assert.NotNull(Feed9(s,5,397).EventId);
        for(int i=6;i<10;i++) Feed9(s,i,397);
        Assert.Null(Feed9(s,10,397).EventId);
        for(int i=11;i<15;i++) Feed9(s,i,397);
        Assert.Equal("NO_SETUP",Feed9(s,15,397).State);
    }
    [Fact]
    public void RecoveryPrefixDoesNotChange()
    {
        var b=Series7(-1);
        string Replay(int n)
        {
            var s=Engine9();
            var rows=Inputs8(b[..n],n).Skip(50).Select((x,i)=>
                s.Observe(Minute9(i) with {Features=x},T.AddMinutes(i))).ToArray();
            return JsonSerializer.Serialize(rows[..20]);
        }
        Assert.Equal(Replay(70),Replay(90));
        Assert.Throws<ArgumentException>(()=>new RecoveryOptions{Lifetime=0}.Validate());
    }
    [Fact]
    public async Task RecoveryApiHubAndPhysicalArchive()
    {
        var clock=new Clock();
        using var h=new Harness();
        var hub=new HubCapture();
        var o=new RecoveryOptions{Live=true,SignalR=true,Archive=true};
        var publisher=new BelRecoveryPublisher(o,new(),new(),clock,hub,h.Archive);
        var profile=new ObservationProfile("LiveObservation",NseCalendar.Date(T),false,false,false,false,"",null);
        var controller=new BelRecoveryController(null!,new(),o,new(),profile,publisher,null!,new());
        Assert.Contains("UNAVAILABLE",JsonSerializer.Serialize(await controller.Latest(null,default)));
        await h.Worker.StartAsync(default);
        for(int i=0;i<11;i++)
        {
            clock.Now=T.AddMinutes(i);
            var m=Minute9(i,i<5?400:397);
            await publisher.Process(m,"fixture9",default);
            await publisher.Process(m,"fixture9",default);
        }
        await h.Worker.StopAsync(default);
        Assert.Equal(11,publisher.History().Length);
        Assert.Equal(2,hub.Events.Count(x=>x=="BelBaseFormationChanged"));
        Assert.Contains("BelRecoveryChanged",hub.Events);
        Assert.Contains("BASE_CONFIRMED",JsonSerializer.Serialize(await controller.Base(null,default)));
        var files=h.Store.Scan().ToArray();
        Assert.Equal(2,files.Length);
        foreach(var (dir,m) in files)
        {
            Assert.Equal(RecoveryRow.Version,m.FeatureVersion);
            Assert.All(await h.Files.ReadAsync(dir,m,m.Files[0],default),row=>Assert.True(row.IsSynthetic));
        }
        _output.WriteLine("RECOVERY-ROOT "+h.Options.RootPath);
    }
}
