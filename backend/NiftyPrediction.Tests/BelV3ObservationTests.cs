using Microsoft.Extensions.Configuration;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    [Fact]
    public async Task MinuteLiveObserverIntegrityFailureDoesNotStopCollectors()
    {
        using var h=new Harness();
        var day=NseCalendar.Date(T);
        var profile=new ObservationProfile("LiveObservation",day,true,false,false,true,"",null);
        ConfigurationManager config=new();
        config["BelV3:Minute:ApprovedDay"]=day.ToString("yyyy-MM-dd");
        config["BelV3:Minute:ArtifactPath"]=Path.Combine(h.Options.RootPath,"missing-release");
        var worker=new BelMinuteLiveWorker(profile,config,null!,h.Archive,null!,new Clock{Now=T});
        await worker.StartAsync(default);
        await worker.StopAsync(default);
        var stats=JsonSerializer.SerializeToElement(worker.Stats);
        Assert.Equal("EXPERIMENTAL_RELEASE_UNAVAILABLE_OR_UNVERIFIED",stats.GetProperty("StartupReason").GetString());
        Assert.False(stats.GetProperty("Ready").GetBoolean());
        worker.Dispose();
    }
    [Fact]
    public async Task MinuteLiveDecisionArchiveRoundTripUsesSeparateVersion()
    {
        using var h=new Harness();
        await h.Worker.StartAsync(default);
        var row=Vector11(Sample11());
        Assert.True(h.Archive.TryAppend(new(null,null,null,null,null,[],row.DecisionUtc,
            Regime:new("bel_v3_minute_decisions",row.ObservationUtc,row.DecisionUtc,"VALID","LIVE_OBSERVATION","test",
                new{ModelVersion=BelMinuteLiveWorker.Version,Decision="NO_TRADE",ResearchOnly=true,Probability=.123},null))));
        await h.Worker.StopAsync(default);
        var manifest=h.Store.Scan().Single(x=>x.Manifest.Dataset=="bel_v3_minute_decisions");
        Assert.Equal(BelMinuteLiveWorker.Version,manifest.Manifest.FeatureVersion);
        var rows=await h.Files.ReadAsync(manifest.Directory,manifest.Manifest,manifest.Manifest.Files.Single(),default);
        Assert.Single(rows);
    }
    [Fact]
    public void MinuteLiveObserverRetainsSourceQualityFreshnessAndSessionGuards()
    {
        var row=Vector11(Sample11());
        var now=row.DecisionUtc.AddMilliseconds(1);
        row=row with{Source="LIVE_OBSERVATION"};
        var day=NseCalendar.Date(row.ObservationUtc);
        Assert.True(BelMinuteLiveWorker.Eligible(row,day,now));
        Assert.False(BelMinuteLiveWorker.Eligible(row with{Quality="UNKNOWN"},day,now));
        Assert.False(BelMinuteLiveWorker.Eligible(row with{Source="SQL_CLOSE_PROXY"},day,now));
        Assert.False(BelMinuteLiveWorker.Eligible(row,day,row.ObservationUtc.AddMinutes(1)));
        Assert.False(BelMinuteLiveWorker.Eligible(row,day.AddDays(1),now));
        Assert.False(BelMinuteLiveWorker.Eligible(row with{AvailableAtUtc=now.AddMinutes(1)},day,now));
        Assert.False(BelMinuteLiveWorker.Eligible(row with{Values=[]},day,now));
        Assert.Equal("BEL-V3-1M-R01",NiftyPrediction.Infrastructure.ParquetFiles.VersionFor("bel_v3_minute_decisions"));
    }
    [Fact]
    public void V3MinuteReplayRejectsLiveFutureAndNonSessionInputs()
    {
        var clock=new Clock{Now=new DateTimeOffset(2026,12,31,0,0,0,TimeSpan.Zero)};
        var profile=new ObservationProfile("Historical",new DateOnly(2026,12,24),false,false,false,false,"",null);
        var service=new NseMcpApi.Controllers.BelMinuteReplayService(null!,profile,new NseCalendar(),clock,null!);
        var t=new DateTimeOffset(2026,12,24,8,30,0,TimeSpan.Zero);
        Assert.True(service.Allowed(t));
        Assert.False(service.Allowed(clock.Now.AddDays(1)));
        Assert.False(service.Allowed(t.ToOffset(TimeSpan.FromHours(5.5))));
        Assert.False(service.Allowed(t.AddHours(3)));
        var live=new NseMcpApi.Controllers.BelMinuteReplayService(null!,profile with {Mode="LiveObservation"},new NseCalendar(),clock,null!);
        Assert.False(live.Allowed(t));
    }

    [Fact]
    public void V3BindingRequiresSeparatePostFreezeApproval()
    {
        ConfigurationManager config=new();
        config["Observation:Mode"]="Historical";
        config["Observation:V3Prospective"]="true";
        ObservationProfile.Bind(config,T);
        Assert.False(config.GetValue<bool>("BelV3:Decisions:Observe"));
        config["Observation:Mode"]="LiveObservation";
        var day=new DateTimeOffset(2026,12,30,4,0,0,TimeSpan.Zero);
        config["Observation:RegularSession"]="2026-12-30";
        foreach(var k in new[]{"PersistenceApproved","PreflightPassed","Depth","Archive","V3Prospective"})
            config["Observation:"+k]="true";
        Assert.Throws<InvalidOperationException>(()=>ObservationProfile.Bind(config,day));
        config["Observation:Prospective"]="true";
        ObservationProfile.Bind(config,day);
        Assert.True(config.GetValue<bool>("BelV3:Decisions:Observe"));
        Assert.True(config.GetValue<bool>("BelV2:Decisions:Observe"));
    }

    [Fact]
    public void V3HashAndQualityGuard()
    {
        var row=Vector11(Sample11());
        var key="base_3";
        var p=BelV3ResearchService.Plans[key];
        var score=new V3Score(key,"RESEARCH_ONLY","NO_TRADE",false,p.ModelHash,p.FeatureOrderHash,
            BelV3ResearchService.Release,p.CalibratorHash,p.ThresholdHash,p.Method,p.Horizon,p.Threshold,
            true,true,"NOT_QUALIFIED",.9,.8,row.ObservationUtc,row.AvailableAtUtc);
        Assert.Equal(score,BelV3ResearchService.Validate(key,score,row,true));
        foreach(var bad in new[]{score with{Qualified=true},score with{CalibratorHash="bad"},score with{ThresholdHash="bad"},
            score with{DiagnosticCall=false},score with{Probability=double.NaN},score with{Timestamp=row.ObservationUtc.AddMinutes(1)}})
            Assert.Equal("UNAVAILABLE",BelV3ResearchService.Validate(key,bad,row,true).Status);
        Assert.Equal("UNAVAILABLE",BelV3ResearchService.Validate(key,score,row,false).Status);
        var record=BelV3DecisionWorker.Record(row,score,true,T);
        Assert.False(record.TradeCandidate);
        Assert.Equal("NO_TRADE",record.Decision);
        Assert.Equal(record.SignalId,BelV3DecisionWorker.Record(row,score,true,T.AddSeconds(1)).SignalId);
    }

    private sealed class V3BatchHandler(V3Score[] result,bool replay=false):HttpMessageHandler
    {
        public int Requests {get;private set;}
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Requests++;
            Assert.Equal("/v3/predict-batch",request.RequestUri!.AbsolutePath);
            using var body=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(107,body.RootElement.GetProperty("names").GetArrayLength());
            Assert.Equal(replay?"SQL_CLOSE_PROXY":"LIVE_OBSERVATION",body.RootElement.GetProperty("row").GetProperty("source").GetString());
            Assert.Equal(replay,body.RootElement.GetProperty("replay").GetBoolean());
            return new(HttpStatusCode.OK){Content=JsonContent.Create(result)};
        }
    }

    [Fact]
    public async Task V3BatchSerializationAndStaleResponse()
    {
        var stamp=new DateTimeOffset(2026,12,30,4,5,0,TimeSpan.Zero);
        var clock=new Clock {Now=stamp.AddSeconds(2)};
        var row=Vector11(Sample11()) with {ObservationUtc=stamp,AvailableAtUtc=stamp,DecisionUtc=stamp,
            CalculationUtc=stamp,Source="LIVE_OBSERVATION",Quality="VALID",Values=new object?[107]};
        var response=BelV3ResearchService.Plans.Select(kv=>{
            var p=kv.Value;
            return new V3Score(kv.Key,"RESEARCH_ONLY","NO_TRADE",false,p.ModelHash,p.FeatureOrderHash,
                BelV3ResearchService.Release,p.CalibratorHash,p.ThresholdHash,p.Method,p.Horizon,p.Threshold,
                true,true,"NOT_QUALIFIED",.95,.9,stamp,stamp);
        }).ToArray();
        using var handler=new V3BatchHandler(response);
        using var http=new HttpClient(handler){BaseAddress=new Uri("http://127.0.0.1:8193/")};
        var service=new BelV3ResearchService(http,clock);
        var cohorts=BelV3ResearchService.Plans.Keys.ToDictionary(k=>k,k=>true);
        Assert.All(await service.Score(row,cohorts,default),r=>Assert.Equal("RESEARCH_ONLY",r.Status));
        Assert.Equal(1,handler.Requests);
        clock.Now=stamp.AddMinutes(1);
        Assert.All(await service.Score(row,cohorts,default),r=>Assert.Equal("UNAVAILABLE",r.Status));
        Assert.Equal(1,handler.Requests);
    }

    [Fact]
    public async Task V3ReplayUsesExplicitAsOfAndRejectsLiveOrFutureInputs()
    {
        var stamp=new DateTimeOffset(2026,12,15,4,41,0,TimeSpan.Zero);
        var clock=new Clock{Now=stamp.AddDays(15)};
        var row=Vector11(Sample11()) with {ObservationUtc=stamp,AvailableAtUtc=stamp,DecisionUtc=stamp,
            CalculationUtc=stamp,Source="SQL_CLOSE_PROXY",Quality="VALID",Values=new object?[107]};
        var response=BelV3ResearchService.Plans.Select(kv=>{
            var p=kv.Value;
            return new V3Score(kv.Key,"RESEARCH_ONLY","NO_TRADE",false,p.ModelHash,p.FeatureOrderHash,
                BelV3ResearchService.Release,p.CalibratorHash,p.ThresholdHash,p.Method,p.Horizon,p.Threshold,
                true,true,"NOT_QUALIFIED",.95,.9,stamp,stamp);
        }).ToArray();
        using var handler=new V3BatchHandler(response,true);
        using var http=new HttpClient(handler){BaseAddress=new Uri("http://127.0.0.1:8193/")};
        var service=new BelV3ResearchService(http,clock);
        var cohorts=BelV3ResearchService.Plans.Keys.ToDictionary(k=>k,k=>true);
        Assert.All(await service.ScoreReplay(row,cohorts,stamp,default),r=>Assert.Equal("RESEARCH_ONLY",r.Status));
        Assert.All(await service.ScoreReplay(row with{Source="LIVE_OBSERVATION"},cohorts,stamp,default),r=>Assert.Equal("UNAVAILABLE",r.Status));
        Assert.All(await service.ScoreReplay(row,cohorts,stamp.AddMinutes(-1),default),r=>Assert.Equal("UNAVAILABLE",r.Status));
        Assert.All(await service.Score(row,cohorts,default),r=>Assert.Equal("UNAVAILABLE",r.Status));
        Assert.Equal(1,handler.Requests);
    }

    [Fact]
    public async Task V3ArchiveAndSignalRNoDuplicate()
    {
        using var h=new Harness();
        using var http=new HttpClient();
        var hub=new HubCapture();
        var config=new ConfigurationManager();
        var profile=new ObservationProfile("LiveObservation",NseCalendar.Date(T),true,false,false,true,"",null);
        using var worker=new BelV3DecisionWorker(profile,config,new(http,new Clock()),h.Archive,hub,new Clock());
        Assert.False(worker.Enabled);
        config["BelV3:Decisions:Observe"]="true";
        config["BelV3:Decisions:SignalR"]="true";
        var row=Vector11(Sample11()) with {Source="LIVE_OBSERVATION",Quality="UNAVAILABLE"};
        await h.Worker.StartAsync(default);
        await worker.StartAsync(default);
        worker.Offer(row,"fixture-v3");
        worker.Offer(row,"fixture-v3");
        await WaitFor(()=>hub.Events.Count==5);
        Assert.False(worker.Acknowledge("unknown"));
        var observation=worker.Latest[0];
        Assert.True(worker.Acknowledge(observation.SignalId));
        Assert.True(worker.Acknowledge(observation.SignalId)); // one distinct client-receipt proof per signal
        var stats=JsonSerializer.SerializeToElement(worker.Stats);
        Assert.Equal(1,stats.GetProperty("Acknowledged").GetInt32());
        Assert.Equal(5,stats.GetProperty("Plans").GetArrayLength());
        Assert.All(worker.Latest,r=>Assert.NotNull(r.InferenceDurationMs));
        await worker.StopAsync(default);
        await h.Worker.StopAsync(default);
        Assert.Equal(0,worker.Drops);
        Assert.Equal(5,hub.Events.Count(e=>e=="BelV3ResearchDecision"));
        var (dir,m)=Assert.Single(h.Store.Scan());
        Assert.Equal("bel_v3_decisions",m.Dataset);
        Assert.Equal("BEL-V3-CAL-1",m.FeatureVersion);
        Assert.Equal(5,(await h.Files.ReadAsync(dir,m,m.Files[0],default)).Count());
        _output.WriteLine("V3-ROOT "+h.Options.RootPath);
    }
}
