using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class ParquetArchiveBackgroundWorker(ArchiveOptions options,BelMarketDataArchiveService queue,
    ArchiveManifests manifests,IParquetArchiveWriter writer,ArchiveRecoveryService recovery) : BackgroundService
{
    private readonly Dictionary<(string,string),ArchiveManifest> _sessions=new();
    private readonly Queue<double> _latencies=new();
    public double[] WriteMilliseconds=>_latencies.ToArray();

    private ArchiveManifest Manifest(string day,string dataset)
    {
        if (_sessions.TryGetValue((day,dataset),out var m)) return m;
        m=new(){TradingDate=day,Dataset=dataset,SessionId=queue.SessionId,
            FeatureVersion=ParquetFiles.VersionFor(dataset),
            CaptureMode=options.CaptureMode,CompressionType=options.Compression};
        manifests.Save(manifests.DirectoryFor(m),m);
        _sessions.Add((day,dataset),m);
        return m;
    }

    private void Save(ArchiveManifest m,bool finish)
    {
        var h=queue.Health();
        m.DroppedCount=h.Dropped+h.Failed;
        m.MissingTimeRanges.RemoveAll(r=>r.Reason is "QUEUE_FULL" or "DISK_STOP" or "WRITE_FAILURE" or
            "INVALID_INPUT" or "DRAIN_TIMEOUT" or "WORKER_STOP" or "MULTIPLE");
        m.MissingTimeRanges.AddRange(h.MissingRanges);
        m.CompletionStatus=m.DroppedCount>0 || queue.Halted?"DEGRADED":
            !finish?"WRITING":m.GapCount+m.InvalidCount>0 || h.Pending!=0?"INCOMPLETE":"COMPLETED";
        manifests.Save(manifests.DirectoryFor(m),m);
    }

    private async Task Flush(List<ArchivePacket> batch,CancellationToken ct)
    {
        if (batch.Count==0) return;
        string? failure=null;
        try
        {
            if (queue.Halted || queue.Free()<options.MinimumFreeDiskGB*1073741824L)
            { queue.Halted=true; failure="DISK_STOP"; return; }
            var groups=batch.SelectMany(p=>ArchiveMapping.Rows(p,options,queue.SessionId))
                .GroupBy(r=>r.TradingDate);
            foreach (var day in groups)
            {
                var diagnostics=day.OfType<DiagnosticRow>().ToArray();
                foreach (string dataset in ParquetFiles.Types.Keys)
                {
                    if (!Include(dataset)) continue;
                    bool derivative=ParquetFiles.VersionFor(dataset)!=ArchiveMapping.Version;
                    if(derivative ? !day.Any(x=>ArchiveMapping.Dataset(x)==dataset) : day.All(x=>x is DerivativeRow or RegimeRow)) continue;
                    var m=Manifest(day.Key,dataset);
                    foreach(var d in derivative?Array.Empty<DiagnosticRow>():diagnostics)
                    {
                        if (d.Reason=="DUPLICATE") m.DuplicateCount+=d.Count;
                        else if (d.Reason is "INVALID" or "OUT_OF_ORDER" or "STALE" or "PARTIAL" ||
                            d.Reason.StartsWith("INVALID_",StringComparison.Ordinal) ||
                            d.Reason.StartsWith("OUT_OF_ORDER_",StringComparison.Ordinal) ||
                            d.Reason.StartsWith("STALE_",StringComparison.Ordinal)) m.InvalidCount+=d.Count;
                        else if (d.Reason is "QUEUE_OVERFLOW" or "DEPTH_GAP" or "RECONNECT" or "ARCHIVE_GAP")
                        {
                            m.GapCount+=d.Count;
                            if (m.MissingTimeRanges.Count<256)
                                m.MissingTimeRanges.Add(new(d.TimestampUtc,d.TimestampUtc,d.Reason,d.Count));
                        }
                    }
                    foreach (var rows in day.Where(r=>ArchiveMapping.Dataset(r)==dataset).Chunk(options.MaxRowsPerFile))
                    {
                        long start=Stopwatch.GetTimestamp();
                        for(int attempt=0;;attempt++)
                        {
                            ct.ThrowIfCancellationRequested();
                            if (queue.Free()<options.MinimumFreeDiskGB*1073741824L)
                            { queue.Halted=true; failure="DISK_STOP"; return; }
                            try
                            {
                                var file="part-"+Guid.NewGuid().ToString("N")+".parquet";
                                var part=await writer.WriteAsync(manifests.DirectoryFor(m),file,rows,ct);
                                m.Files.Add(part);
                                break;
                            }
                            catch(IOException) when(attempt<2)
                            { await Task.Delay(100<<attempt,ct); }
                        }
                        if (_latencies.Count==4096) _latencies.Dequeue();
                        _latencies.Enqueue(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    }
                    Save(m,false);
                }
            }
        }
        catch(Exception ex)
        {
            failure=ex is OperationCanceledException?"DRAIN_TIMEOUT":"WRITE_FAILURE";
            queue.Halted=true;
        }
        finally { queue.Finish(batch,failure); batch.Clear(); }
    }

    private bool Include(string dataset)=>dataset switch
    {
        "market_depth"=>options.EnableDepthArchive,"order_book"=>options.EnableOrderBookArchive,
        "order_flow"=>options.EnableOrderFlowArchive,"liquidity"=>options.EnableLiquidityArchive,
        "events"=>options.EnableEventArchive,_=>true
    };

    // Complete the channel before cancelling so a normal shutdown drains buffered writes.
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Queue.Writer.TryComplete();
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(options.DrainSeconds));
        if (ExecuteTask!=null)
            try { await ExecuteTask.WaitAsync(limit.Token); }
            catch(OperationCanceledException) { queue.Halted=true; }
        await base.StopAsync(limit.Token);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        await Task.Yield();
        var batch=new List<ArchivePacket>(options.BatchSize);
        var reader=queue.Queue.Reader;
        FileStream? lease=null;
        try
        {
            options.Validate();
            ArchiveManifests.Check(manifests.Root);
            Directory.CreateDirectory(manifests.Root);
            lease=recovery.Lock(queue.SessionId);
            await recovery.VerifyAsync(stoppingToken);
            using var timer=new PeriodicTimer(TimeSpan.FromSeconds(options.FlushIntervalSeconds));
            var tick=timer.WaitForNextTickAsync(stoppingToken).AsTask();
            var ready=reader.WaitToReadAsync(stoppingToken).AsTask();
            while (true)
            {
                await Task.WhenAny(ready,tick);
                if (tick.IsCompleted)
                {
                    if (!await tick) break;
                    await Flush(batch,stoppingToken);
                    tick=timer.WaitForNextTickAsync(stoppingToken).AsTask();
                }
                if (!ready.IsCompleted) continue;
                if (!await ready) break;
                while (batch.Count<options.BatchSize && reader.TryRead(out var p)) batch.Add(p);
                if (batch.Count>=options.BatchSize) await Flush(batch,stoppingToken);
                ready=reader.WaitToReadAsync(stoppingToken).AsTask();
            }
            await Flush(batch,stoppingToken);
        }
        catch(Exception) { queue.Halted=true; }
        finally
        {
            queue.Queue.Writer.TryComplete();
            while(reader.TryRead(out var p)) batch.Add(p);
            if (batch.Count>0) queue.Finish(batch,"WORKER_STOP");
            foreach(var m in _sessions.Values)
                try { Save(m,true); } catch(Exception) { queue.Halted=true; }
            lease?.Dispose();
            queue.Stopped=true;
        }
    }
}
