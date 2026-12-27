using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed record ReplayRequest(string Symbol,DateOnly TradingDate,DateTimeOffset? FromTime=null,
    DateTimeOffset? ToTime=null,double ReplaySpeed=0,string Dataset="all",bool ValidateOnly=false,string? SessionId=null);
public sealed record ReplaySummary(long Rows,long Snapshots,long Comparisons,long Transitions,
    long Segments,long Mismatches,double Seconds);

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
                if(row is not DerivativeRow && row.TimestampUtc<last && source.Manifest.Dataset!="diagnostics")
                    throw new InvalidDataException("Reordered records.");
                if(source.Manifest.Dataset=="market_depth" && segment==row.ContinuitySegmentId &&
                    (row.SequenceNumber<=sequence || row.SequenceNumber==null && row.TimestampUtc==last ||
                     row.SequenceNumber-sequence>1)) throw new InvalidDataException("Invalid continuity.");
                segment=row.ContinuitySegmentId;
                last=row.TimestampUtc;
                sequence=row.SequenceNumber;
                yield return row;
            }
        }
    }

    public async Task<ReplaySummary> RunAsync(ReplayRequest request,CancellationToken ct=default)
    {
        if (request.Symbol!="BEL" || request.FromTime>request.ToTime || !double.IsFinite(request.ReplaySpeed) ||
            request.ReplaySpeed<0 || request.Dataset!="all" && !ParquetFiles.Types.ContainsKey(request.Dataset))
            throw new ArgumentException("Invalid replay selection.");
        var sw=Stopwatch.StartNew();
        var sources=manifests.Scan().Where(s=>s.Manifest.TradingDate==request.TradingDate.ToString("yyyy-MM-dd") &&
            (request.SessionId==null || request.SessionId==s.Manifest.SessionId)).ToArray();
        if(sources.Select(s=>s.Manifest.SessionId).Distinct().Count()!=1 ||
            sources.Any(s=>s.Manifest.CompletionStatus!="COMPLETED"))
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
