using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Hubs;

public sealed class MarketSyncWorker(IServiceScopeFactory scopes,IMarketSyncStore store,MarketSyncOptions options,
    IHubContext<MarketHub> hub,TimeProvider clock):BackgroundService
{
    private readonly Channel<string> queue=Channel.CreateUnbounded<string>(new(){SingleReader=true});
    private readonly SemaphoreSlim gate=new(1,1);
    private string? active;
    private CancellationTokenSource? cancellation;
    private FileStream? reservation;
    private MarketSyncPreview? startupPreview;
    public override void Dispose(){reservation?.Dispose();base.Dispose();}
    public object Status=>new{ActiveJob=active,StartupDetectionOnly=!options.StartupRecoveryAuthorized,StartupCoverage=startupPreview,ResearchOnly=true,Decision="NO_TRADE"};
    public async Task<MarketSyncJob> Start(string previewId,bool authorized,bool registeredIpConfirmed,CancellationToken ct,string? resumeId=null)
    {
        if(!authorized||!registeredIpConfirmed)throw new ArgumentException("Explicit historical API/SQL repair authorization and registered-IP confirmation are required.");
        await gate.WaitAsync(ct);
        try
        {
            if(active!=null)throw new InvalidOperationException("A market sync job is already active.");
            var history=await store.History(ct);
            var old=resumeId==null?null:(history.SingleOrDefault(j=>j.Id==resumeId)??throw new ArgumentException("Unknown job."));
            if(old?.State=="Completed"||old?.Active==true)throw new ArgumentException("Job cannot be resumed in this state.");
            var preview=old?.Preview??await store.Preview(previewId,ct)??throw new ArgumentException("Preview not found.");
            if(old==null&&(clock.GetUtcNow()-preview.AsOfUtc>TimeSpan.FromMinutes(15)||preview.AsOfUtc>clock.GetUtcNow()))throw new ArgumentException("Preview expired; recalculate coverage.");
            if(preview.Coverage.Any(c=>c.UnverifiedDates>0))throw new ArgumentException("Calendar coverage is unverified; sync withheld.");
            if(preview.Actionable==0)throw new ArgumentException("No missing or invalid completed candles in this preview.");
            Directory.CreateDirectory(store.DirectoryPath);
            try{reservation=new FileStream(Path.Combine(store.DirectoryPath,"execution.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
            catch(IOException){throw new InvalidOperationException("Another process owns market collection.");}
            var now=clock.GetUtcNow();var job=old==null?new MarketSyncJob(Guid.NewGuid().ToString("N"),preview,"Queued",now,now,[]):
                old with{State="Queued",UpdatedUtc=now,Diagnostic=null,Progress=null};
            active=job.Id;
            try{
                var folder=Path.Combine(store.DirectoryPath,job.Id);Directory.CreateDirectory(folder);
                await File.WriteAllTextAsync(Path.Combine(folder,$"authorization-{Guid.NewGuid():N}.json"),JsonSerializer.Serialize(new{
                    ApprovedAtUtc=now,PreviewId=preview.Id,Action=old==null?"START":"RESUME",HistoricalRequestsAuthorized=true,SqlRepairAuthorized=true,RegisteredIpConfirmed=true,
                    Classification="HISTORICAL_RECOVERY",ResearchOnly=true,Decision="NO_TRADE"}),ct);
                await store.Save(job,ct);await queue.Writer.WriteAsync(job.Id,ct);return job;
            }
            catch{active=null;reservation.Dispose();reservation=null;throw;}
        }finally{gate.Release();}
    }
    public async Task Cancel(string id,CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try{
            if(id!=active)throw new ArgumentException("Job is not active.");
            cancellation?.Cancel();var job=(await store.History(ct)).Single(j=>j.Id==id);
            await store.Save(job with{State=cancellation==null?"Cancelled":"Cancelling",UpdatedUtc=clock.GetUtcNow()},ct);
        }finally{gate.Release();}
    }
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        try
        {
            await gate.WaitAsync(stopping);
            try{
                Directory.CreateDirectory(store.DirectoryPath);
                try{
                    using var bootstrapLease=new FileStream(Path.Combine(store.DirectoryPath,"execution.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                    foreach(var old in await store.History(stopping))if(old.Active)await store.Save(old with{State="Interrupted",Diagnostic="API stopped before job completion; explicit authorized resume required.",UpdatedUtc=clock.GetUtcNow()},stopping);
                }catch(IOException){/* Another API owns execution; never rewrite its active job. */}
            }finally{gate.Release();}
            if(options.DetectOnStartup)
            {
                using var scope=scopes.CreateScope();var p=await scope.ServiceProvider.GetRequiredService<MarketSyncPlanner>().Preview(new("Today"),stopping);
                startupPreview=p;
                await File.WriteAllTextAsync(Path.Combine(store.DirectoryPath,"startup-coverage.json"),JsonSerializer.Serialize(p,new JsonSerializerOptions(JsonSerializerDefaults.Web)),stopping);
                if(options.StartupRecoveryAuthorized&&options.RegisteredIpConfirmed&&options.StartupAuthorizationUntilUtc>clock.GetUtcNow()&&p.Actionable>0&&p.Coverage.All(c=>c.UnverifiedDates==0))
                    await Start(p.Id,true,true,stopping);
            }
        }catch(Exception)when(!stopping.IsCancellationRequested){/* A sync readiness failure must not stop the API or live collectors. */}
        await foreach(var id in queue.Reader.ReadAllAsync(stopping))
        {
            try{await Run(id,stopping);}
            catch(Exception)when(!stopping.IsCancellationRequested){/* Preserve the host if the durable store is unavailable. */}
            finally{await gate.WaitAsync(CancellationToken.None);try{cancellation?.Dispose();cancellation=null;active=null;reservation?.Dispose();reservation=null;}finally{gate.Release();}}
        }
    }
    private async Task Publish(MarketSyncJob job,CancellationToken ct)
    {
        await store.Save(job,ct);
        try{await hub.Clients.All.SendAsync("MarketDataSyncProgress",job,ct);}catch(Exception)when(!ct.IsCancellationRequested){}
    }
    private async Task Run(string id,CancellationToken stopping)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(stopping);
        MarketSyncJob job;
        await gate.WaitAsync(stopping);try{
            job=(await store.History(stopping)).Single(j=>j.Id==id);
            if(job.State=="Cancelled")return;
            cancellation=linked;
        }finally{gate.Release();}
        var ct=linked.Token;
        try
        {
            job=job with{State="Preflight",UpdatedUtc=clock.GetUtcNow()};await Publish(job,ct);
            using(var scope=scopes.CreateScope())
            {
                var settings=scope.ServiceProvider.GetRequiredService<IOptions<SmartApiOptions>>().Value;
                if(new[]{settings.ApiKey,settings.ClientCode,settings.Pin,settings.TotpSecret,settings.ClientLocalIp,settings.ClientPublicIp,settings.MacAddress}.Any(string.IsNullOrWhiteSpace))
                    throw new SyncBlockedException("MISSING_CONFIGURATION: required SmartAPI credentials/network settings are missing.");
                using var network=scope.ServiceProvider.GetRequiredService<IHttpClientFactory>().CreateClient();network.Timeout=TimeSpan.FromSeconds(15);
                var actual=(await network.GetStringAsync("https://api.ipify.org",ct)).Trim();
                if(!SmartApiOptionsConfiguration.PublicIpv4MatchesObserved(settings.ClientPublicIp,actual))throw new SyncBlockedException("IP_MISMATCH: configured header differs from observed outbound IPv4. Verify registered network; no broker request made.");
            }
            var results=job.Results.ToList();var dirty=(job.ChangedDates??[]).ToHashSet();bool incomplete=false;
            var previousRepairs=new Dictionary<SyncSelection,int>();
            var repairPath=Path.Combine(store.DirectoryPath,id,"repairs");
            if(Directory.Exists(repairPath))foreach(var path in Directory.EnumerateFiles(repairPath,"*.prepared.json"))
            {
                if(!File.Exists(path.Replace(".prepared.json",".committed.json")))throw new SyncBlockedException("REPAIR_COMMIT_UNCERTAIN: prepared provenance has no commit marker; review SQL before resuming.");
                using var provenance=JsonDocument.Parse(await File.ReadAllTextAsync(path,ct));
                foreach(var repair in provenance.RootElement.GetProperty("Rows").EnumerateArray())
                {
                    var candle=repair.GetProperty("Replacement");dirty.Add(NseCalendar.Date(candle.GetProperty("StartUtc").GetDateTimeOffset()));
                    if(repair.GetProperty("Original").ValueKind==JsonValueKind.Null)continue;
                    var key=new SyncSelection(candle.GetProperty("Symbol").GetString()!,candle.GetProperty("Interval").GetInt32());previousRepairs[key]=previousRepairs.GetValueOrDefault(key)+1;
                }
            }
            for(int i=job.CurrentSeries;i<job.Preview.Coverage.Length;i++)
            {
                var coverage=job.Preview.Coverage[i];if(coverage.Missing+coverage.Invalid==0)continue;
                using var scope=scopes.CreateScope();var sp=scope.ServiceProvider;
                var repairs=new HistoricalRepairRepository(sp.GetRequiredService<MarketDataDbContext>(),Path.Combine(store.DirectoryPath,id,"repairs"),clock);
                job=job with{State="Collecting",CurrentSeries=i,Progress=null,CurrentRepaired=0,UpdatedUtc=clock.GetUtcNow()};await Publish(job,ct);
                var settings=sp.GetRequiredService<IOptions<SmartApiOptions>>();
                using var http=sp.GetRequiredService<IHttpClientFactory>().CreateClient();http.Timeout=TimeSpan.FromSeconds(60);
                var source=new SmartApiHistoricalCandleClient(http,sp.GetRequiredService<ISmartApiSessionProvider>(),sp.GetRequiredService<IHistoricalRequestRateLimiter>(),
                    sp.GetRequiredService<IRetryDelay>(),settings,Microsoft.Extensions.Logging.Abstractions.NullLogger<SmartApiHistoricalCandleClient>.Instance,
                    sp.GetRequiredService<NseCalendar>(),sp.GetRequiredService<IHistoricalRawResponseArchive>(),stopOnForbidden:true);
                var cached=new SyncResponseCache(source,Path.Combine(store.DirectoryPath,id,"responses"));
                var statusStore=new ReportingStore(sp.GetRequiredService<IMarketCollectionStatusStore>(),async progress=>{
                    job=job with{Progress=progress,CurrentRepaired=previousRepairs.GetValueOrDefault(coverage.Series)+repairs.Repaired,UpdatedUtc=clock.GetUtcNow()};await Publish(job,CancellationToken.None);
                });
                var runner=new HistoricalCandleBackfillService(sp.GetRequiredService<IInstrumentResolver>(),cached,repairs,statusStore,
                    new FileHistoricalCheckpointStore(Path.Combine(store.DirectoryPath,id,"checkpoints")),clock);
                BackfillStatusDto? result=null;
                try
                {
                    result=await runner.RunAsync(new(coverage.Series.Symbol,(CandleInterval)coverage.Series.Interval,job.Preview.FromDate,job.Preview.ToDate,true,
                        CompletedThroughUtc:job.Preview.ToDate==NseCalendar.Date(job.Preview.AsOfUtc)?job.Preview.AsOfUtc:null),ct);
                }
                finally
                {
                    dirty.UnionWith(repairs.ChangedDates);
                    if(result!=null){results.RemoveAll(r=>r.Series==coverage.Series);results.Add(new(coverage.Series,result.Status,result.InsertedCandles,previousRepairs.GetValueOrDefault(coverage.Series)+repairs.Repaired,result.SkippedDuplicates,result.FailedRequests));}
                    job=job with{Results=results.ToArray(),ChangedDates=dirty.ToArray(),UpdatedUtc=clock.GetUtcNow()};await store.Save(job,CancellationToken.None);
                }
                if(result.Status!="Completed"){incomplete=true;break;}
                job=job with{CurrentSeries=i+1,Progress=null,CurrentRepaired=0};await store.Save(job,ct);
            }
            using(var verification=scopes.CreateScope())
            {
                var repo=verification.ServiceProvider.GetRequiredService<IMarketCandleRepository>();
                foreach(var c in job.Preview.Coverage)
                {
                    var starts=HistoricalCandleBackfillService.ExpectedStarts(c.Series.Symbol,(CandleInterval)c.Series.Interval,job.Preview.FromDate,job.Preview.ToDate)
                        .Where(t=>t.AddMinutes(c.Series.Interval)<=job.Preview.AsOfUtc).ToArray();
                    if(starts.Length==0)continue;
                    var rows=await repo.GetAsync(c.Series.Symbol,(CandleInterval)c.Series.Interval,starts[0],starts[^1],ct);
                    var valid=HistoricalCandleQualityValidator.ExistingValidStarts(c.Series.Symbol,(CandleInterval)c.Series.Interval,job.Preview.FromDate,job.Preview.ToDate,rows,job.Preview.AsOfUtc);
                    if(starts.Any(t=>!valid.Contains(t)))incomplete=true;
                }
            }
            job=job with{State="Recomputing",UpdatedUtc=clock.GetUtcNow()};await Publish(job,ct);
            var research=await Recompute(job,ct);
            job=job with{State=incomplete?"CompletedWithGaps":"Completed",Research=research,Progress=null,Diagnostic=(incomplete?"Unavailable slots remain checkpointed; explicitly resume after review. ":"")+"Historical recovery and research outputs are RETROSPECTIVE, excluded from original prospective validation.",UpdatedUtc=clock.GetUtcNow()};await Publish(job,ct);
            await hub.Clients.All.SendAsync("MarketDataSyncCompleted",job,ct);
        }
        catch(OperationCanceledException)
        {await Publish(job with{State=stopping.IsCancellationRequested?"Interrupted":"Cancelled",Diagnostic="Completed SQL batches/provenance retained. Resume requires explicit authorization.",UpdatedUtc=clock.GetUtcNow()},CancellationToken.None);}
        catch(SyncBlockedException e){await Publish(job with{State="Blocked",Diagnostic=e.Message,UpdatedUtc=clock.GetUtcNow()},CancellationToken.None);}
        catch(SmartApiException e){await Publish(job with{State="Failed",Diagnostic=$"PROVIDER_HTTP_{e.HttpStatusCode}: {e.ProviderErrorCode??e.Code}. Collection stopped; HTTP 403 is never retried by sync.",UpdatedUtc=clock.GetUtcNow()},CancellationToken.None);}
        catch(Exception e){await Publish(job with{State="Failed",Diagnostic=$"SYNC_{e.GetType().Name}: collection withheld or interrupted; inspect local diagnostics and resume explicitly.",UpdatedUtc=clock.GetUtcNow()},CancellationToken.None);}
    }
    private async Task<SyncResearchResult> Recompute(MarketSyncJob job,CancellationToken ct)
    {
        int features=0,eligible=0,scored=0,unavailable=0;
        var folder=Path.Combine(store.DirectoryPath,job.Id);Directory.CreateDirectory(folder);
        await using var file=new StreamWriter(Path.Combine(folder,$"retrospective-predictions-{Guid.NewGuid():N}.jsonl"),false);
        foreach(var day in (job.ChangedDates??[]).Order())
        {
            using var scope=scopes.CreateScope();var sp=scope.ServiceProvider;
            var cutoff=NseCalendar.Close(day);if(cutoff>job.Preview.AsOfUtc)cutoff=job.Preview.AsOfUtc;
            var rows=await sp.GetRequiredService<BelV2FeatureService>().History(cutoff,ct);features+=rows.Length;
            for(int i=0;i<rows.Length;i++)
            {
                ct.ThrowIfCancellationRequested();var row=rows[i];
                if(row.Quality!="VALID"){
                    unavailable+=15;await file.WriteLineAsync(JsonSerializer.Serialize(new{Classification="RETROSPECTIVE",RecomputedAtUtc=clock.GetUtcNow(),row.ObservationUtc,Status="UNAVAILABLE",row.Reason,Decision="NO_TRADE"}));continue;
                }eligible++;
                var five=await sp.GetRequiredService<BelV3ResearchService>().ScoreReplay(row,BelV3ResearchService.Cohorts(rows[..(i+1)]),row.ObservationUtc,ct);
                JsonElement minute;
                try{minute=await sp.GetRequiredService<NseMcpApi.Controllers.BelMinuteReplayService>().Score(row,ct);}
                catch(Exception e)when(!ct.IsCancellationRequested&&e is HttpRequestException or TaskCanceledException or JsonException){
                    minute=JsonSerializer.SerializeToElement(new{Status="UNAVAILABLE",Reason="EXPERIMENTAL_SIDECAR_UNAVAILABLE",Predictions=Array.Empty<object>()},new JsonSerializerOptions(JsonSerializerDefaults.Web));
                }
                var one=minute.ValueKind==JsonValueKind.Object&&minute.TryGetProperty("predictions",out var predictions)&&predictions.ValueKind==JsonValueKind.Array?predictions.EnumerateArray().ToArray():[];
                var success=five.Count(s=>s.Status=="RESEARCH_ONLY")+one.Count(p=>p.GetProperty("status").GetString()=="RESEARCH_ONLY");scored+=success;unavailable+=15-success;
                await file.WriteLineAsync(JsonSerializer.Serialize(new{Classification="RETROSPECTIVE",RecomputedAtUtc=clock.GetUtcNow(),Input=row,Five=five,Minute=minute,Decision="NO_TRADE",ResearchOnly=true},new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            }
        }
        return new(features,eligible,scored,unavailable);
    }
    private sealed class ReportingStore(IMarketCollectionStatusStore inner,Func<BackfillStatusDto,Task> report):IMarketCollectionStatusStore
    {
        public Task<BackfillStatusDto?> GetAsync(CancellationToken ct)=>inner.GetAsync(ct);
        public async Task SetAsync(BackfillStatusDto status,CancellationToken ct){await inner.SetAsync(status,ct);await report(status);}
    }
    private sealed class SyncBlockedException(string message):Exception(message);
}
