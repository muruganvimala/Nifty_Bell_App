using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi;

public sealed class ObservationMonitor(ObservationProfile profile,ObservationSignals signals,NseCalendar calendar,
    IServiceScopeFactory scopes,TimeProvider clock,IHostApplicationLifetime lifetime,BelMarketDepthService depth,
    BelDerivativesService derivatives,BelMarketDataArchiveService archive,ArchiveOptions archiveOptions,
    ILogger<ObservationMonitor> logger,Hubs.BelDecisionWorker? decisions=null,Hubs.BelFeaturePublisher? features=null,Hubs.BelV3DecisionWorker? v3=null):BackgroundService
{
    private volatile object status=new {State="STARTING"};
    public object Status=>status;
    private readonly DateTimeOffset started=clock.GetUtcNow();
    private readonly HttpClient http=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromSeconds(3)};
    private TimeSpan cpu;
    private DateTimeOffset previous;
    private ObservationCoverage[] coverage=[];
    private long failures;
    private DateTimeOffset? lastCheck;
    private ArchiveStorage? storage;
    private object? lastPython;
    private async Task<bool> ProbeV3(CancellationToken ct)
    {
        try
        {
            using var response=await http.GetAsync("http://127.0.0.1:8193/v3/model-status",ct);
            response.EnsureSuccessStatusCode();
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root=doc.RootElement;
            return root.GetProperty("release").GetString()==BelV3ResearchService.Release &&
                root.GetProperty("researchOnly").GetBoolean() && !root.GetProperty("activation").GetBoolean() &&
                root.GetProperty("decision").GetString()=="NO_TRADE" && root.GetProperty("plans").GetArrayLength()==5;
        }
        catch(Exception) when(!ct.IsCancellationRequested){return false;}
    }
    private async Task<bool> Probe(int port,CancellationToken ct)
    {
        for(int attempt=0;attempt<3;attempt++)
        {
            try
            {
                var path=port==8193?"model-status":"health";
                using var response=await http.GetAsync($"http://127.0.0.1:{port}/{path}",ct);
                if(response.IsSuccessStatusCode)
                {
                    using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var root=doc.RootElement;
                    if(port==8193) return root.GetProperty("release").GetString()==BelSignalDecisionService.Release &&
                        root.GetProperty("researchOnly").GetBoolean() && !root.GetProperty("activation").GetBoolean() &&
                        root.GetProperty("decision").GetString()=="NO_TRADE" && root.GetProperty("plans").GetArrayLength()==71;
                    if(root.GetProperty("status").GetString()=="ok" &&
                       (port==8000?root.GetProperty("modelHash").GetString()?.Length==64:
                        root.GetProperty("service").GetString()==(port==8188?"BEL5":"BEL1"))) return true;
                }
            }
            catch(Exception) when(!ct.IsCancellationRequested) {}
            if(attempt<2) await Task.Delay(250<<attempt,ct);
        }
        return false;
    }
    public static string Classify(bool healthy,bool live,bool session,bool fresh)=>
        !healthy?"DEGRADED":!live?"HEALTHY":!session?"MARKET_CLOSED":fresh?"HEALTHY":"DEGRADED";

    private async Task Refresh(CancellationToken ct,bool finish=false)
    {
        var now=clock.GetUtcNow();
        var day=profile.Live?profile.Day:NseCalendar.Date(now);
        var open=NseCalendar.Open(day);
        var close=NseCalendar.FeedClose(day,profile.Futures || profile.Options);
        var regular=calendar.IsTradingDay(day);
        var session=regular && now>=open && now<close;
        bool sql=false;
        MarketCandle[] bars=[];
        PredictionHistory[] models=[];
        BelPaperSignal[] paper=[];
        var probes=finish?null:Task.WhenAll(new[]{8000,8188,8190,8193}.Select(p=>Probe(p,ct)));
        var v3Probe=!finish && v3?.Enabled==true?ProbeV3(ct):null;
        try
        {
            using var scope=scopes.CreateScope();
            var db=scope.ServiceProvider.GetService<MarketDataDbContext>();
            if(db!=null)
            {
                if(db.Database.IsRelational()) db.Database.SetCommandTimeout(5);
                sql=await db.Database.CanConnectAsync(ct);
                if(sql && regular && profile.Live)
                {
                    bars=await db.Candles.AsNoTracking().Where(c=>c.StartUtc>=open && c.StartUtc<close &&
                        c.StartUtc<now).ToArrayAsync(ct);
                    coverage=ObservationReport.Coverage(day,now,bars);
                    if(finish)
                    {
                        models=await db.Predictions.AsNoTracking().Where(p=>p.InputCandleTimeUtc>=open &&
                            p.InputCandleTimeUtc<close && p.PredictionTimeUtc>=started && p.PredictionTimeUtc<=now).ToArrayAsync(ct);
                        paper=await db.BelPaperSignals.AsNoTracking().Where(p=>p.TimestampUtc>open && p.TimestampUtc<=close &&
                            p.RecordedUtc>=started && p.RecordedUtc<=now).ToArrayAsync(ct);
                    }
                }
            }
        }
        catch(Exception) when(!ct.IsCancellationRequested) {sql=false;failures++;}
        var health=archive.Health();
        if(archive.Enabled && (finish || lastCheck==null || now-lastCheck>=TimeSpan.FromMinutes(1)))
        {
            try { storage=archive.Storage();lastCheck=now; }
            catch(Exception) {failures++;storage=null;}
        }
        var book=depth.Read(false).Status;
        var flow=depth.ReadFlow().Status;
        var liquidity=depth.ReadLiquidity().Status;
        var v=derivatives.Latest;
        var n=signals.Nifty.Read(now);
        var b=signals.Bel.Read(now);
        var python=probes==null?null:await probes;
        bool? v3Healthy=v3Probe==null?null:await v3Probe;
        if(python!=null) lastPython=new {Nifty=python[0],Bel5=python[1],Bel1=python[2],Cal01=python[3],V3=v3Healthy};
        var stats=derivatives.Stats;
        bool future=v?.Futures.Current?.Quality.FreshOI==true;
        bool options=v?.Options.FirstOrDefault()?.Chain is {} chain && chain.FreshQuoteLegs>0 && chain.FreshQuoteLegs==chain.Contracts.Length;
        bool fresh=n.Fresh && b.Fresh && (!profile.Depth || book.CollectorStatus=="RECEIVING" && flow.FeatureAvailable &&
            liquidity.CollectorStatus=="RECEIVING") && (!profile.Futures || future) && (!profile.Options || options) &&
            coverage.All(c=>c.MissingStartsUtc.All(t=>t.AddMinutes(c.Minutes).AddSeconds(15)>now));
        bool ok=sql && python?.All(x=>x)!=false && v3Healthy!=false && (!archive.Enabled || storage!=null &&
            health.WriterStatus!="DEGRADED" && storage.AvailableBytes>archiveOptions.MinimumFreeDiskGB*1073741824L) &&
            n.Drops+b.Drops+book.Dropped+stats.Dropped+stats.ArchiveDrops+signals.PredictionFailures+failures+
            (decisions?.Drops??0)+(features?.Drops??0)+(v3?.Drops??0)==0;
        using var process=Process.GetCurrentProcess();
        var time=process.TotalProcessorTime;
        double? utilization=previous==default || now<=previous?null:
            100*(time-cpu).TotalSeconds/(now-previous).TotalSeconds/Environment.ProcessorCount;
        previous=now;cpu=time;
        var partial=started>open || now<close || !sql || coverage.Any(x=>x.MissingStartsUtc.Length>0);
        status=new {
            State=finish?"STOPPED":Classify(ok,profile.Live,session,fresh),profile.Mode,Day=day,StartedUtc=started,
            CheckedUtc=now,SessionOpenUtc=open,SessionCloseUtc=close,PartialSession=profile.Live && partial,
            Sql=sql?"HEALTHY":"UNAVAILABLE",Python=lastPython,
            Authentication=n.Connection=="CONNECTED" || b.Connection=="CONNECTED"?"SESSION_OBTAINED":"UNAVAILABLE",
            Nifty=n,Bel=b,SignalR=new {Mapped=true,Clients=NseMcpApi.Hubs.MarketHub.Connections},
            Depth=book,ObiSnapshots=book.Accepted,Ofi=flow,Liquidity=liquidity,Derivatives=new {stats,profile.Futures,profile.Options,
                FutureFresh=future,OptionsFresh=options,FutureUtc=v?.Futures.Current?.Quote.ExchangeTimestampUtc,
                OptionsReceiving=v?.Options.Any(x=>x.Chain.FreshQuoteLegs>0)==true,
                Chain=v?.Options.Select(x=>new {x.Chain.Expiry,x.Chain.FreshLegs,x.Chain.FreshQuoteLegs,x.Chain.ExpectedLegs,x.Chain.MonitoredLegs,x.Chain.StaleOrMissingLegs,x.Chain.SpotFresh,x.Chain.Coverage}),
                signals.FuturesPackets,signals.OptionsPackets,signals.OiPackets,signals.IvPackets},
            Archive=health,Storage=storage,Research=decisions?.Stats,ResearchV3=v3?.Stats,FeatureDrops=features?.Drops,
            FreeDiskBytes=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(profile.Reports))!).AvailableFreeSpace,CpuPercent=utilization,MemoryBytes=process.WorkingSet64,PeakBytes=process.PeakWorkingSet64,
            Coverage=coverage,signals.PredictionFailures,signals.Skipped,signals.Completed,MonitorFailures=failures,
            ResearchOnly=true
        };
        if(!finish) return;
        ArchiveSession[] files=[];
        bool manifestsAvailable=true;
        try
        {
            if(archive.Enabled) files=archive.Sessions().Where(x=>x.Date==day.ToString("yyyy-MM-dd") &&
                x.SessionId==archive.SessionId).ToArray();
        }
        catch(Exception) {manifestsAvailable=false;}
        var report=new {System=status,ArchiveSession=files,ManifestsAvailable=manifestsAvailable,SqlComplete=sql,Predictions=sql?(int?)(models.Length+
            paper.Count(p=>p.Inputs.TargetAProbability!=null)+paper.Count(p=>p.Inputs.TargetBProbability!=null)):null,
            NoTrade=sql?(int?)paper.Count(p=>p.Status=="NO_TRADE"):null,
            Observations=paper.Length,Outcomes=sql?ObservationReport.Evaluate(day,now,bars,paper,models):null,
            ModelCoverage=models.GroupBy(x=>x.ModelVersion).Select(g=>new {Version=g.Key,Count=g.Count()}),
            Warning="Research only. Movement labels are retrospective. No profitability inference."};
        Directory.CreateDirectory(profile.Reports);
        var file=Path.Combine(profile.Reports,$"BEL-{day:yyyyMMdd}-{now:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file+".tmp",JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),ct);
        File.Move(file+".tmp",file);
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        while(!ct.IsCancellationRequested)
        {
            if(File.Exists(profile.StopFile) || profile.Live && clock.GetUtcNow()>=NseCalendar.FeedClose(profile.Day,profile.Futures || profile.Options).AddMinutes(2))
            {lifetime.StopApplication();return;}
            try {await Refresh(ct);}
            catch(Exception) when(!ct.IsCancellationRequested)
            {
                failures++;
                status=new {State="DEGRADED",profile.Mode,Reason="Monitoring unavailable"};
            }
            await Task.Delay(TimeSpan.FromSeconds(5),clock,ct);
        }
    }
    public override async Task StopAsync(CancellationToken ct)
    {
        await base.StopAsync(ct);
        if(profile.Live)
            try {await Refresh(ct,true);}
            catch(Exception) {logger.LogError("Daily report unavailable. Verify SQL and report directory.");}
        http.Dispose();
    }
}
