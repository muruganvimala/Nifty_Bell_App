using Microsoft.Extensions.Configuration;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static ResearchScore Score13()=>new("base_5",1,T,
        "22321e4be5ebddc8635ee2b213cf37d12f4f0c17ba514f9f5bec2b25f6ae1ba5",
        "WF01R/CAL01",BelSignalDecisionService.Release,"temperature",.9,.88,true,.55,5,.7,.65,false,"NO_TRADE");

    [Fact]
    public void NoPromotionAndRejectBadScores()
    {
        var q=new SignalQuery("base_5",1,T);
        var s=Score13();
        var result=BelSignalDecisionService.Decide(q,T,s);
        Assert.False(result.TradeCandidate);
        Assert.Equal("NO_TRADE",result.Decision);
        Assert.Equal("NOT_QUALIFIED",result.AbstentionReason);
        foreach(var bad in new[]{s with {Qualified=true},s with {Release="other"},s with {ModelHash="other"},
            s with {Threshold=.2},s with {Timestamp=T.AddMinutes(1)},s with {Probability=double.NaN},
            s with {Probability=1.01},s with {Raw=-.5}})
            Assert.Equal("UNAVAILABLE",BelSignalDecisionService.Decide(q,T,bad).Decision);
    }

    [Theory]
    [InlineData(.9,true,false,"NO_TRADE")]
    [InlineData(.49,true,true,"NO_TRADE")]
    [InlineData(.5,true,true,"WATCH")]
    [InlineData(.8,true,true,"EARLY_WARNING")]
    [InlineData(.9,true,true,"HIGH_CONFIDENCE_RESEARCH")]
    [InlineData(.95,false,true,"NO_TRADE")]
    public void GateStates(double p,bool gate,bool qualified,string state)=>
        Assert.Equal(state,BelSignalDecisionService.Classify(p,.5,gate,qualified));

    [Fact]
    public async Task DecisionRejectsStaleFutureMissingAndWrongCohort()
    {
        var clock=new Clock();
        using var http=new HttpClient();
        var service=new BelSignalDecisionService(http,clock,new());
        var r=Vector11(Sample11());
        Assert.False(BelSignalDecisionService.Cohort(new("base_5"),[r]));
        Assert.False(BelSignalDecisionService.Known(new("base_5",2)));
        Assert.False(BelSignalDecisionService.Known(new(Symbol:"NIFTY")));
        Assert.Equal("UNAVAILABLE",(await service.Score(new(AsOfUtc:T.AddMinutes(1)),[r],default)).Decision);
        Assert.Equal("UNAVAILABLE",(await service.Score(new(AsOfUtc:T),[r with {Values=[]}],default)).Decision);
        clock.Now=T.AddMinutes(1);
        Assert.Equal("UNAVAILABLE",(await service.Score(new(),[r with {Source="LIVE_OBSERVATION"}],default)).Decision);
    }

    [Fact]
    public async Task ProspectiveAbstentionDeduplicatesAndArchives()
    {
        using var h=new Harness();
        using var http=new HttpClient();
        var hub=new HubCapture();
        var config=new ConfigurationManager();
        var profile=new ObservationProfile("LiveObservation",NseCalendar.Date(T),true,false,false,true,"",null);
        using var worker=new BelDecisionWorker(profile,config,new(http,new Clock(),new()),h.Archive,hub);
        Assert.False(worker.Enabled);
        config["BelV2:Decisions:Observe"]="true";
        config["BelV2:Decisions:SignalR"]="true";
        Assert.True(worker.Enabled);
        await h.Worker.StartAsync(default);
        await worker.StartAsync(default);
        var r=Vector11(Sample11()) with {Source="synthetic",Quality="UNAVAILABLE"};
        worker.Offer(r,"fixture13");
        worker.Offer(r,"fixture13");
        await WaitFor(()=>hub.Events.Count==2);
        await worker.StopAsync(default);
        await h.Worker.StopAsync(default);
        Assert.Equal(2,hub.Events.Count(e=>e=="BelResearchDecision"));
        Assert.Equal(0,worker.Drops);
        var (dir,m)=Assert.Single(h.Store.Scan());
        Assert.Equal("BEL-CAL-1",m.FeatureVersion);
        Assert.Equal(2,(await h.Files.ReadAsync(dir,m,m.Files[0],default)).Count());
        _output.WriteLine("CAL-ROOT "+h.Options.RootPath);
    }
}
