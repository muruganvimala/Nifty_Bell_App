using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using System.Diagnostics;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Hubs;

public sealed record V3Observation(string SignalId,string Symbol,string ModelVersion,string FeatureVersion,DateTimeOffset ObservationUtc,
    DateTimeOffset FeatureAvailableAtUtc,DateTimeOffset FeatureDecisionUtc,DateTimeOffset FeatureCalculationUtc,
    DateTimeOffset RecordedAtUtc,string Source,string Quality,bool Cohort,V3Score Score)
{
    public double? InferenceDurationMs {get;init;}
    public double? QueueDelayMs {get;init;}
    public bool ResearchOnly=>true;
    public bool TradeCandidate=>false;
    public string Decision=>"NO_TRADE";
    public string Version=>"BEL-V3-CAL-1";
}

public sealed class BelV3DecisionWorker(ObservationProfile profile,IConfiguration config,BelV3ResearchService service,
    BelMarketDataArchiveService archive,IHubContext<MarketHub> hub,TimeProvider clock):BackgroundService
{
    private readonly Channel<(BelFeatureRow Row,string Segment)> queue=Channel.CreateBounded<(BelFeatureRow,string)>(16);
    private readonly List<BelFeatureRow> session=[];
    private long dropped,archived,unavailable,sent;
    private volatile bool reviewRequired;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,V3Observation> latest=new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,V3Observation> recorded=new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,DateTimeOffset> dispatches=new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,DateTimeOffset> acknowledgements=new();
    public V3Observation[] Latest=>latest.Values.OrderBy(x=>x.Score.Target).ToArray();
    public bool Enabled=>profile.Live && profile.Archive && archive.Enabled && config.GetValue<bool>("BelV3:Decisions:Observe");
    public long Drops=>Interlocked.Read(ref dropped);
    public bool Acknowledge(string signalId)
    {
        if(!Enabled || string.IsNullOrWhiteSpace(signalId) || !dispatches.TryGetValue(signalId,out var dispatch) ||
            !recorded.ContainsKey(signalId) || clock.GetUtcNow()<dispatch) return false;
        acknowledgements.TryAdd(signalId,clock.GetUtcNow());
        return true;
    }
    private object[] PlanStats()
    {
        var observations=recorded.Values.ToArray();
        return BelV3ResearchService.Plans.Keys.Select(key=>{
            var rows=observations.Where(r=>r.Score.Target==key).ToArray();
            var scored=rows.Where(r=>r.Score.Status=="RESEARCH_ONLY").ToArray();
            var acknowledged=rows.Where(r=>acknowledgements.ContainsKey(r.SignalId)).ToArray();
            return (object)new {Target=key,Observations=rows.Length,CandidateRows=rows.Count(r=>r.Quality=="VALID" && r.Cohort),
                Scored=scored.Length,Unavailable=rows.Length-scored.Length,LatestSuccessfulUtc=scored.Length==0?(DateTimeOffset?)null:scored.Max(r=>r.ObservationUtc),
                Rejections=rows.Where(r=>r.Score.Status=="UNAVAILABLE").GroupBy(r=>r.Score.AbstentionReason).ToDictionary(g=>g.Key,g=>g.Count()),
                MeanInferenceMs=rows.Select(r=>r.InferenceDurationMs).Average(),
                MeanSuccessfulInferenceMs=scored.Select(r=>r.InferenceDurationMs).Average(),
                MaxDecisionLatencyMs=rows.Length==0?(double?)null:rows.Max(r=>(r.RecordedAtUtc-r.ObservationUtc).TotalMilliseconds),
                Dispatched=rows.Count(r=>dispatches.ContainsKey(r.SignalId)),Acknowledged=acknowledged.Length,
                MeanAcknowledgementLatencyMs=acknowledged.Length==0?(double?)null:acknowledged.Average(r=>(acknowledgements[r.SignalId]-r.RecordedAtUtc).TotalMilliseconds)};
        }).ToArray();
    }
    public object Stats=>new {Enabled,ReviewRequired=reviewRequired,Drops,Pending=queue.Reader.Count,
        Archived=Interlocked.Read(ref archived),Unavailable=Interlocked.Read(ref unavailable),Sent=Interlocked.Read(ref sent),
        Acknowledged=acknowledgements.Count,Plans=PlanStats(),
        Release=BelV3ResearchService.Release,ResearchOnly=true,Decision="NO_TRADE"};
    public void Offer(BelFeatureRow row,string segment)
    {
        if(Enabled && !reviewRequired && !queue.Writer.TryWrite((row,segment))) Interlocked.Increment(ref dropped);
    }
    public override async Task StopAsync(CancellationToken ct)
    {
        queue.Writer.TryComplete();
        try { if(ExecuteTask!=null) await ExecuteTask.WaitAsync(ct); }
        finally { await base.StopAsync(ct); }
    }
    public static V3Observation Record(BelFeatureRow row,V3Score score,bool cohort,DateTimeOffset now)=>
        new($"BEL:{score.Target}:{score.ModelHash}:{score.CalibratorHash}:{score.ThresholdHash}:{row.ObservationUtc.UtcTicks}",
            "BEL",BelV3ResearchService.ModelVersion,row.FeatureVersion,row.ObservationUtc,row.AvailableAtUtc,
            row.DecisionUtc,row.CalculationUtc,now,row.Source,row.Quality,cohort,score);
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if(!Enabled) return;
        try
        {
            // On a restarted same-day capture, do not create ambiguous duplicate archive sessions.
            // The operator must reconcile the previous durable session before later-date capture.
            reviewRequired=archive.Sessions().Any(x=>x.Dataset=="bel_v3_decisions" && x.Date==profile.Day.ToString("yyyy-MM-dd"));
        }
        catch(Exception){reviewRequired=true;}
        if(reviewRequired){Interlocked.Increment(ref dropped);return;}
        await foreach(var (row,segment) in queue.Reader.ReadAllAsync(ct))
        {
            if(NseCalendar.Date(row.ObservationUtc)!=profile.Day || row.Source!="LIVE_OBSERVATION" ||
                session.Count>0 && row.ObservationUtc<=session[^1].ObservationUtc) continue;
            session.Add(row);
            var cohorts=BelV3ResearchService.Cohorts(session);
            V3Score[] results;
            var started=Stopwatch.GetTimestamp();
            var queueDelay=Math.Max(0,(clock.GetUtcNow()-row.DecisionUtc).TotalMilliseconds);
            try { results=await service.Score(row,cohorts,ct); }
            catch(Exception) when(!ct.IsCancellationRequested)
            {
                Interlocked.Increment(ref dropped);
                results=BelV3ResearchService.Plans.Keys.Select(k=>BelV3ResearchService.Missing(k,"RESEARCH_WORKER_ERROR")).ToArray();
            }
            var inferenceMs=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            foreach(var score in results)
            {
                try
                {
                    var now=clock.GetUtcNow();
                    var record=Record(row,score,cohorts[score.Target],now) with {InferenceDurationMs=inferenceMs,QueueDelayMs=queueDelay};
                    if(score.Status=="UNAVAILABLE") Interlocked.Increment(ref unavailable);
                    if(!archive.TryAppend(new(null,null,null,null,null,[],now,Regime:new("bel_v3_decisions",
                        row.ObservationUtc,now,row.Quality,row.Source,segment,record,score.AbstentionReason))))
                        Interlocked.Increment(ref dropped);
                    else
                    {
                        Interlocked.Increment(ref archived);
                        recorded[record.SignalId]=record;
                        latest[score.Target]=record;
                        if(config.GetValue<bool>("BelV3:Decisions:SignalR"))
                        {
                            dispatches[record.SignalId]=clock.GetUtcNow();
                            await hub.Clients.Group(MarketHub.BelGroup).SendAsync("BelV3ResearchDecision",record,ct);
                            Interlocked.Increment(ref sent);
                        }
                    }
                }
                catch(Exception) when(!ct.IsCancellationRequested){Interlocked.Increment(ref dropped);}
            }
        }
    }
}
