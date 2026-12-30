using System.Threading.Channels;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

// Counts are atomic archive envelopes. An envelope may generate several dataset rows.
public sealed class BelMarketDataArchiveService(ArchiveOptions options,ArchiveManifests manifests)
    : IMarketDataArchive,IArchiveHealthService
{
    internal readonly Channel<ArchivePacket> Queue=Channel.CreateBounded<ArchivePacket>(
        new BoundedChannelOptions(options.ChannelCapacity){SingleReader=true,FullMode=BoundedChannelFullMode.Wait});
    private readonly object _gate=new();
    private readonly List<MissingRange> _loss=[];
    private long _accepted,_queued,_written,_failed,_dropped,_peak;
    private DateTimeOffset? _lastWrite;
    private string _segment=Guid.NewGuid().ToString("N");
    private string? _previous;
    private MarketDepthSnapshot? _last;
    internal volatile bool Halted;
    internal volatile bool Stopped;
    internal int Problems;
    internal long Verified;
    public bool Enabled=>options.Enabled;
    public string SessionId {get;}=Guid.NewGuid().ToString("N");

    private void Loss(long start,long end,string reason,long count)
    {
        if (_loss.Count>0 && _loss[^1].Reason==reason)
            _loss[^1]=_loss[^1] with {ToUtc=end,Count=_loss[^1].Count+count};
        else if (_loss.Count>=256)
            _loss[^1]=new(_loss[^1].FromUtc,end,"MULTIPLE",_loss[^1].Count+count);
        else _loss.Add(new(start,end,reason,count));
    }

    public bool TryAppend(ArchiveInput input)
    {
        if (!Enabled) return false;
        lock(_gate)
        {
            var b=input.Book;
            long at=ArchiveMapping.Stamp(input.Available);
            bool diagnostic=input.Reason!=null;
            _accepted++;
            if (b!=null)
            {
                if (b.Symbol!="BEL" || b.Exchange!="NSE" || b.Source!="SmartAPI.SnapQuote" ||
                    b.InstrumentToken.Length is 0 or >25 || !b.InstrumentToken.All(char.IsAsciiDigit) ||
                    b.ExchangeTimestampUtc>b.ReceivedTimestampUtc || b.ReceivedTimestampUtc>input.Available ||
                    b.DataQuality is not (MarketDepthQuality.VALID or MarketDepthQuality.PARTIAL))
                {
                    _dropped++; Loss(at,at,"INVALID_INPUT",1); return false;
                }
                if (_last!=null && NseCalendar.Date(b.ExchangeTimestampUtc)==NseCalendar.Date(_last.ExchangeTimestampUtc) &&
                    (b.ExchangeTimestampUtc<_last.ExchangeTimestampUtc ||
                    b.SequenceNumber<=_last.SequenceNumber ||
                    b.SequenceNumber==null && b.ExchangeTimestampUtc==_last.ExchangeTimestampUtc))
                {
                    input=new(null,null,null,null,null,[],input.Available,"DUPLICATE");
                    b=null;
                    diagnostic=true;
                }
                else if (_last!=null && NseCalendar.Date(b.ExchangeTimestampUtc)==NseCalendar.Date(_last.ExchangeTimestampUtc)
                    && b.SequenceNumber.HasValue!=_last.SequenceNumber.HasValue && !diagnostic)
                {
                    input=input with {Reason="DEPTH_GAP"};
                    diagnostic=true;
                }
            }
            if (diagnostic && input.Reason!="DUPLICATE" && !input.Reason!.StartsWith("OUT_OF_ORDER",StringComparison.Ordinal) ||
                b!=null && (_last==null ||
                NseCalendar.Date(b.ExchangeTimestampUtc)!=NseCalendar.Date(_last.ExchangeTimestampUtc) ||
                input.Flow!=null && input.Flow.Latest==null))
            {
                _segment=Guid.NewGuid().ToString("N");
                _previous=null;
                _last=null;
            }
            string id=Guid.NewGuid().ToString("N");
            if (Halted || !Queue.Writer.TryWrite(new(input,id,_previous,_segment)))
            {
                _dropped++;
                Loss(at,at,Halted?"DISK_STOP":"QUEUE_FULL",1);
                _previous=null; _last=null;
                return false;
            }
            if (b!=null) { _last=b; _previous=id; }
            _queued++;
            _peak=Math.Max(_peak,Queue.Reader.Count);
            return true;
        }
    }

    public ValueTask AppendAsync(MarketDepthSnapshot snapshot,CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryAppend(new(snapshot,null,null,null,null,[],snapshot.ReceivedTimestampUtc)))
            throw new InvalidOperationException("Archive unavailable.");
        return ValueTask.CompletedTask;
    }

    internal void Finish(List<ArchivePacket> batch,string? error)
    {
        lock(_gate)
        {
            if (error==null) { _written+=batch.Count; _lastWrite=DateTimeOffset.UtcNow; }
            else
            {
                _failed+=batch.Count;
                Loss(ArchiveMapping.Stamp(batch[0].Input.Available),ArchiveMapping.Stamp(batch[^1].Input.Available),error,batch.Count);
            }
        }
    }

    public ArchiveHealth Health()
    {
        lock(_gate)
        {
            long verified=Interlocked.Read(ref Verified);
            return new(Enabled,!Enabled?"DISABLED":Halted || _loss.Count>0 || Problems>0?"DEGRADED":
                Stopped?"STOPPED":"WRITING",_accepted,_queued,_written,_failed,_dropped,_queued-_written-_failed,
                Queue.Reader.Count/(double)options.ChannelCapacity,_peak/(double)options.ChannelCapacity,
                _lastWrite,verified==0?null:new DateTimeOffset(verified,TimeSpan.Zero),Problems,_loss.ToArray());
        }
    }

    public ArchiveSession[] Sessions()=>!Enabled?[]:manifests.Scan().Select(x=>x.Manifest)
        .Select(m=>new ArchiveSession(m.SessionId,m.Dataset,m.TradingDate,m.CaptureMode,m.CompletionStatus,m.TotalRows,
            m.Files.Count,m.DroppedCount,m.DuplicateCount,m.GapCount,m.InvalidCount,m.MissingTimeRanges)).ToArray();

    internal long Free()=>new DriveInfo(Path.GetPathRoot(Path.GetFullPath(options.RootPath))!).AvailableFreeSpace;
    public ArchiveStorage Storage()
    {
        if (!Enabled) return new(0,0,0,0,null,null,null,null,null,null);
        long free=Free(),size=0;
        var files=manifests.Scan().SelectMany(x=>x.Manifest.Files.Select(f=>(x.Manifest.Dataset,x.Manifest.TradingDate,Part:f))).ToArray();
        if (Directory.Exists(manifests.Root))
            foreach(var path in Directory.EnumerateFiles(manifests.Root,"*",new EnumerationOptions{
                RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint}))
            {
                var info=new FileInfo(path);
                size+=info.Length;
            }
        var today=NseCalendar.Date(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd");
        long daily=files.Where(f=>f.TradingDate==today).Sum(f=>f.Part.FileSize);
        long count=files.Where(f=>f.Dataset=="market_depth").Sum(f=>f.Part.Rows);
        long parquet=files.Sum(f=>f.Part.FileSize);
        double? average=count==0?null:files.Where(f=>f.Dataset=="market_depth").Sum(f=>f.Part.FileSize)/(double)count;
        string? date=files.Select(f=>f.TradingDate).OrderDescending().FirstOrDefault();
        var measured=files.Where(f=>f.TradingDate==date).ToArray();
        double? elapsed=measured.Length==0?null:(measured.Max(f=>f.Part.LastTimestampUtc)-measured.Min(f=>f.Part.FirstTimestampUtc))/(double)TimeSpan.TicksPerSecond;
        ArchiveDatasetUsage[] usage=[];
        double? session=null;
        if(elapsed>=60 && DateOnly.TryParseExact(date,"yyyy-MM-dd",out var day))
        {
            var end=NseCalendar.FeedClose(day,measured.Any(f=>f.Dataset is "futures_quotes" or "option_quotes"));
            var seconds=(end-NseCalendar.Open(day)).TotalSeconds;
            if(seconds>0)
            {
                usage=measured.GroupBy(f=>f.Dataset).Select(g=>{
                    long bytes=g.Sum(f=>f.Part.FileSize),rows=g.Sum(f=>f.Part.Rows);
                    var rate=bytes/elapsed.Value;
                    return new ArchiveDatasetUsage(g.Key,bytes,rows,rate,rate*seconds);
                }).OrderBy(x=>x.Dataset).ToArray();
                session=usage.Sum(x=>x.ProjectedSessionBytes);
            }
        }
        return new(free,size,daily,files.Length,average,parquet==0?null:files.Sum(f=>f.Part.UncompressedBytes)/(double)parquet,
            session>0?Math.Max(0,free-options.MinimumFreeDiskGB*1073741824L)/session:null,session*30,session*90,session*250)
            {ProjectionDate=date,ObservedSeconds=elapsed,ProjectedSessionBytes=session,Datasets=usage};
    }
}
