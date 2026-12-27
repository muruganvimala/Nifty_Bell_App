using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class ArchiveOptions
{
    public const string Section="BelV2:Archive";
    public bool Enabled {get;set;}
    public string RootPath {get;set;}="";
    public string CaptureMode {get;set;}="live";
    public string Compression {get;set;}="Zstd";
    public int BatchSize {get;set;}=5000;
    public int MaxRowsPerFile {get;set;}=5000;
    public int FlushIntervalSeconds {get;set;}=10;
    public int ChannelCapacity {get;set;}=50000;
    public int MinimumFreeDiskGB {get;set;}=5;
    public int DrainSeconds {get;set;}=30;
    public bool EnableDepthArchive {get;set;}=true;
    public bool EnableOrderBookArchive {get;set;}=true;
    public bool EnableOrderFlowArchive {get;set;}=true;
    public bool EnableLiquidityArchive {get;set;}=true;
    public bool EnableEventArchive {get;set;}=true;
    public bool EnableAutomaticDeletion {get;set;}
    public int EstimatedUpdatesPerSecond {get;set;}=100;

    public void Validate(bool api=false)
    {
        if (CaptureMode is not ("live" or "synthetic" or "replay") || api && CaptureMode!="live" ||
            Compression is not ("Snappy" or "Zstd") || EnableAutomaticDeletion ||
            BatchSize is <1 or >50000 || MaxRowsPerFile is <1 or >50000 ||
            FlushIntervalSeconds is <1 or >300 || ChannelCapacity is <1 or >250000 ||
            DrainSeconds is <1 or >300 || MinimumFreeDiskGB<0 || EstimatedUpdatesPerSecond is <1 or >100000 ||
            Enabled && (!Path.IsPathFullyQualified(RootPath) ||
            RootPath.Split('/','\\').Any(x=>x is ".." or ".") ||
            Path.GetFullPath(RootPath)==Path.GetPathRoot(RootPath) ||
            RootPath.StartsWith(@"\\") || RootPath.Contains(':',StringComparison.Ordinal) && RootPath.LastIndexOf(':')!=1))
            throw new InvalidOperationException("Invalid or unsafe archive configuration.");
    }
}

public interface IMarketDataArchive : IMarketDepthArchive
{
    bool Enabled {get;}
    bool TryAppend(ArchiveInput input);
}
public interface IParquetArchiveWriter
{
    Task<ArchivePart> WriteAsync(string directory,string file,ArchiveRow[] rows,CancellationToken ct);
}
public interface IParquetArchiveReader
{
    Task<ArchiveRow[]> ReadAsync(string directory,ArchiveManifest manifest,ArchivePart part,CancellationToken ct);
}
public interface IArchiveManifestService
{
    void Save(string directory,ArchiveManifest manifest);
    IEnumerable<(string Directory,ArchiveManifest Manifest)> Scan();
}
public interface IArchiveHealthService
{
    ArchiveHealth Health();
    ArchiveStorage Storage();
    ArchiveSession[] Sessions();
}
