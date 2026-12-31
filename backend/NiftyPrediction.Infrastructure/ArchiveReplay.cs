using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed record ReplayRequest(string Symbol,DateOnly TradingDate,DateTimeOffset? FromTime=null,
    DateTimeOffset? ToTime=null,double ReplaySpeed=0,string Dataset="all",bool ValidateOnly=false,string? SessionId=null,
    bool Retrospective=false);
public sealed record ReplaySummary(long Rows,long Snapshots,long Comparisons,long Transitions,
    long Segments,long Mismatches,double Seconds)
{
    public bool Retrospective {get;init;}
    public long? OfiComparisons {get;init;}
    public long? OfiResets {get;init;}
    public long? LiquidityEvents {get;init;}
    public long? LiquidityDiscontinuities {get;init;}
    public RetrospectiveDerivativeSummary? Derivatives {get;init;}
}
public sealed record RetrospectiveDerivativeSummary(int Quotes,int Accepted,int Rejected,int FuturesContracts,int OptionContracts,
    int OiObservations,int IvObservations,IReadOnlyDictionary<string,int> RejectionReasons);

// Standalone composition root. No API host, database, paper journal, publisher or broker dependencies.
public sealed class ArchiveReplay(ArchiveManifests manifests,IParquetArchiveReader reader)
{
    private sealed class ReplayClock : TimeProvider
    {
        public DateTimeOffset Now;
        public override DateTimeOffset GetUtcNow()=>Now;
    }

    private async IAsyncEnumerable<ArchiveRow> Rows((string Directory,ArchiveManifest Manifest) source,
        [EnumeratorCancellation] CancellationToken ct)
    {
        long? last=null,sequence=null;
        string? segment=null;
        foreach(var part in source.Manifest.Files)
        {
            foreach(var row in await reader.ReadAsync(source.Directory,source.Manifest,part,ct))
            {
                if(row is not DerivativeRow && row.TimestampUtc<last && source.Manifest.Dataset is not ("diagnostics" or "cash_auction_observations" or "cash_quote_observations"))
                    throw new InvalidDataException("Reordered records.");
                if(source.Manifest.Dataset=="market_depth" && segment==row.ContinuitySegmentId &&
                    (row.SequenceNumber<=sequence || row.SequenceNumber==null && row.TimestampUtc==last ||
                     row.SequenceNumber.HasValue!=sequence.HasValue)) throw new InvalidDataException("Invalid continuity.");
                segment=row.ContinuitySegmentId;
                last=row.TimestampUtc;
                sequence=row.SequenceNumber;
                yield return row;
            }
        }
    }

    private async Task<RetrospectiveDerivativeSummary?> ReplayDerivatives(
        Dictionary<string,(string Directory,ArchiveManifest Manifest)> parts,CancellationToken ct)
    {
        List<(DerivativeQuote Quote,string Segment)> quotes=[];
        foreach(string dataset in new[]{"futures_quotes","option_quotes"})
        {
            if(!parts.TryGetValue(dataset,out var source)) continue;
            await foreach(var row in Rows(source,ct))
            {
                var q=JsonSerializer.Deserialize<DerivativeQuote>(((DerivativeRow)row).Payload)??throw new InvalidDataException("Missing observed quote.");
                quotes.Add((q,row.ContinuitySegmentId));
            }
        }
        if(quotes.Count==0)return null;
        var tape=new DerivativeTape(new(),new());
        string? segment=null;
        int accepted=0,oi=0,iv=0;
        HashSet<string> futures=[],options=[];
        Dictionary<string,int> rejected=[];
        foreach(var (q,s) in quotes.OrderBy(x=>x.Quote.AvailableAtUtc))
        {
            if(segment!=s){tape.Restart(q.ReceivedTimestampUtc);segment=s;}
            if(tape.Add(q) is {} error)
            {
                error=tape.RejectionReason??error;
                rejected[error]=rejected.GetValueOrDefault(error)+1;
                continue;
            }
            accepted++;
            (q.Instrument.OptionType==null?futures:options).Add(q.Instrument.InstrumentToken);
            if(q.OpenInterest!=null)oi++;
            if(q.Greeks?.ImpliedVolatility!=null)iv++;
        }
        return new(quotes.Count,accepted,quotes.Count-accepted,futures.Count,options.Count,oi,iv,rejected);
    }

    public async Task<ReplaySummary> RunAsync(ReplayRequest request,CancellationToken ct=default,
        BelMicrostructureFeatureService? micro=null,Action<BelMicrostructureSnapshot>? observe=null)
    {
        if (request.Symbol!="BEL" || request.FromTime>request.ToTime || !double.IsFinite(request.ReplaySpeed) ||
            request.ReplaySpeed<0 || request.Dataset!="all" && !ParquetFiles.Types.ContainsKey(request.Dataset))
            throw new ArgumentException("Invalid replay selection.");
        var sw=Stopwatch.StartNew();
        var sources=manifests.Scan().Where(s=>s.Manifest.TradingDate==request.TradingDate.ToString("yyyy-MM-dd") &&
            (request.SessionId==null || request.SessionId==s.Manifest.SessionId)).ToArray();
        if(sources.Select(s=>s.Manifest.SessionId).Distinct().Count()!=1 ||
            sources.Any(s=>s.Manifest.CompletionStatus!="COMPLETED" &&
                (!request.Retrospective || s.Manifest.CompletionStatus!="INCOMPLETE")))
            throw new InvalidDataException("Select one complete session.");
        var parts=sources.ToDictionary(s=>s.Manifest.Dataset);
        if (request.Dataset!="all" && !parts.ContainsKey(request.Dataset)) throw new InvalidDataException("Dataset absent.");
        bool Selected(string name)=>request.Dataset=="all" || request.Dataset==name;
        bool InRange(long time)=>!(ArchiveMapping.Time(time)<request.FromTime || ArchiveMapping.Time(time)>request.ToTime);
        long rows=0,snapshots=0,comparisons=0,transitions=0,segments=0,bad=0;
        ReplaySummary Summary()=>new(rows,snapshots,comparisons,transitions,segments,bad,sw.Elapsed.TotalSeconds);
        if(request.ValidateOnly || !parts.ContainsKey("market_depth") || request.Dataset!="all" && ParquetFiles.VersionFor(request.Dataset)!=ArchiveMapping.Version || request.Dataset=="diagnostics")
        {
            foreach(var s in parts.Where(p=>Selected(p.Key)))
                await foreach(var r in Rows(s.Value,ct)) if(InRange(r.TimestampUtc)) rows++;
            return Summary();
        }

        var clock=new ReplayClock();
        var settings=new ArchiveOptions{Enabled=true,CaptureMode=sources[0].Manifest.CaptureMode};
        var depth=new MarketDepthOptions();
        var flowOptions=new OrderFlowOptions{Enabled=true};
        var liqOptions=new LiquidityOptions{Enabled=true};
        var obi=new OrderBookImbalanceCalculator(depth);
        var flow=new BelOrderFlowService(flowOptions,new OrderFlowImbalanceCalculator(flowOptions),
            new OrderFlowStatisticsService(flowOptions),new(flowOptions));
        var liquid=new BelLiquidityDetectionService(liqOptions,flowOptions,new LiquidityCalculator(liqOptions,depth),
            new LiquidityStatistics(liqOptions),new LiquidityEvents(liqOptions,settings),clock);
        var status=new BelDepthStatus("BEL","RECEIVING",MarketDepthQuality.VALID,"",0,0,0,0,0,0,0,
            MarketDepthQuality.VALID,new Dictionary<string,long>(),0);
        if(request.Retrospective)
        {
            if(!parts.ContainsKey("market_depth") || !parts.ContainsKey("diagnostics") ||
                request.FromTime!=null || request.ToTime!=null || request.ReplaySpeed!=0)
                throw new InvalidDataException("Retrospective replay requires complete captured depth and diagnostics.");
            var diagnostics=new List<DiagnosticRow>();
            await foreach(var r in Rows(parts["diagnostics"],ct)) diagnostics.Add((DiagnosticRow)r);
            // Historical DEPTH_GAP markers were generated by the incorrect +1 assumption. Timestamp gaps,
            // explicit loss and rejection diagnostics remain hard boundaries in corrected retrospective processing.
            var boundaries=diagnostics.Where(d=>d.Reason is "RECONNECT" or "DISCONNECTED" or "QUEUE_OVERFLOW" or
                "ARCHIVE_GAP" or "MARKET_CLOSED" || d.Reason.StartsWith("INVALID",StringComparison.Ordinal) ||
                d.Reason.StartsWith("STALE",StringComparison.Ordinal)).OrderBy(d=>d.AvailableAtUtc).ToArray();
            int next=0;
            await foreach(var r in Rows(parts["market_depth"],ct))
            {
                clock.Now=ArchiveMapping.Time(r.AvailableAtUtc);
                while(next<boundaries.Length && boundaries[next].AvailableAtUtc<=r.AvailableAtUtc)
                {
                    flow.Reset(boundaries[next].Reason);
                    micro?.Reset(boundaries[next].Reason);
                    liquid.Reset(boundaries[next++].Reason);
                    segments++;
                }
                var book=ArchiveMapping.ToBook((DepthRow)r);
                var ob=obi.Calculate(book);
                flow.Accept(book);
                liquid.Accept(book,ob,flow.Current);
                var feature=micro?.Add(book,ob,flow.Current,liquid.Current,clock.Now,clock.Now,
                    DateTimeOffset.UtcNow,"RETROSPECTIVE_RECONSTRUCTION");
                if(feature!=null)observe?.Invoke(feature);
                transitions+=liquid.DrainChanges().Length;
                snapshots++;
            }
            var fd=flow.Read(status).Status.Diagnostics;
            var ld=liquid.Read(status).Status.Diagnostics;
            var derivativeSummary=await ReplayDerivatives(parts,ct);
            return new ReplaySummary(snapshots+diagnostics.Count,snapshots,0,transitions,segments,0,sw.Elapsed.TotalSeconds)
                {Retrospective=true,OfiComparisons=fd.Comparisons,OfiResets=fd.Resets,
                    LiquidityEvents=ld.EventsCreated,LiquidityDiscontinuities=ld.Discontinuities,
                    Derivatives=derivativeSummary};
        }
        var streams=parts.Where(p=>Selected(p.Key) && ParquetFiles.VersionFor(p.Key)==ArchiveMapping.Version && p.Key is not ("market_depth" or "diagnostics"))
            .ToDictionary(p=>p.Key,p=>Rows(p.Value,ct).GetAsyncEnumerator(ct));
        string? segment=null,previous=null;
        DateTimeOffset? last=null;
        try
        {
            if (!parts.ContainsKey("market_depth")) throw new InvalidDataException("Missing base depth.");
            await foreach(var r in Rows(parts["market_depth"],ct))
            {
                if (ArchiveMapping.Time(r.TimestampUtc)>request.ToTime) break;
                bool selected=InRange(r.TimestampUtc);
                var book=ArchiveMapping.ToBook((DepthRow)r);
                if (selected && request.ReplaySpeed>0 && last.HasValue)
                    await Task.Delay((book.ReceivedTimestampUtc-last.Value)/request.ReplaySpeed,ct);
                if (selected) { last=book.ReceivedTimestampUtc; snapshots++; rows++; }
                clock.Now=ArchiveMapping.Time(r.AvailableAtUtc);
                if(segment!=r.ContinuitySegmentId)
                {
                    segments++;
                    flow.Reset("SEGMENT");
                    liquid.Reset("SEGMENT");
                    previous=null;
                    segment=r.ContinuitySegmentId;
                }
                var ob=obi.Calculate(book);
                flow.Accept(book);
                liquid.Accept(book,ob,flow.Current);
                var packet=new ArchivePacket(new(book,ob,flow.Read(status),liquid.Current,liquid.Coverage,
                    liquid.DrainChanges(),clock.Now),r.SnapshotId,previous,segment);
                previous=r.SnapshotId;
                foreach(var expected in ArchiveMapping.Rows(packet,settings,r.SessionId))
                {
                    var name=ArchiveMapping.Dataset(expected);
                    if (!streams.TryGetValue(name,out var stream)) continue;
                    if (!await stream.MoveNextAsync()) { bad++; continue; }
                    if (!selected) continue;
                    var actual=stream.Current;
                    if (expected is EventRow ev && actual is EventRow saved)
                    {
                        ev.EventId=saved.EventId; // execution-local GUID
                        transitions++;
                    }
                    if (JsonSerializer.Serialize<object>(expected)!=JsonSerializer.Serialize<object>(actual)) bad++;
                    comparisons++;
                    rows++;
                }
            }
            if (request.ToTime==null)
                foreach(var stream in streams.Values)
                    while(await stream.MoveNextAsync()) bad++;
        }
        finally { foreach(var stream in streams.Values) await stream.DisposeAsync(); }
        return Summary();
    }
}
