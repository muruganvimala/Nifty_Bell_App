using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using Parquet;
using Parquet.Serialization;

namespace NiftyPrediction.Infrastructure;

public sealed class ParquetFiles(ArchiveOptions options) : IParquetArchiveWriter,IParquetArchiveReader
{
    public static string VersionFor(string dataset)=>dataset is "cash_quote_observations" or "cash_auction_observations"?"BEL-CASH-OBS-1":
        dataset=="bel_v3_minute_decisions"?"BEL-V3-1M-R01":
        dataset=="bel_microstructure_features"?BelMicrostructureSnapshot.FeatureVersion:
        dataset=="bel_v3_decisions"?"BEL-V3-CAL-1":dataset=="bel_v2_decisions"?"BEL-CAL-1":dataset=="bel_v2_features"?BelFeatureRow.Version:
        dataset is "breakout_trap_features" or "breakout_trap_events"?TrapRow.Version:
        dataset is "recovery_features" or "recovery_events"?RecoveryRow.Version:
        dataset.StartsWith("sudden_movement_")?MovementRow.Version:Types[dataset]==typeof(RegimeRow)?BelMarketRegimeResult.Version:
        Types[dataset]==typeof(DerivativeRow)?DerivativeQuote.Version:ArchiveMapping.Version;
    public static readonly Dictionary<string,Type> Types=new()
    {
        {"cash_auction_observations",typeof(RegimeRow)},
        {"cash_quote_observations",typeof(RegimeRow)},
        {"bel_v2_features",typeof(RegimeRow)},
        {"bel_v2_decisions",typeof(RegimeRow)},
        {"bel_v3_decisions",typeof(RegimeRow)},
        {"bel_v3_minute_decisions",typeof(RegimeRow)},
        {"bel_microstructure_features",typeof(RegimeRow)},
        {"breakout_trap_features",typeof(RegimeRow)},{"breakout_trap_events",typeof(RegimeRow)},
        {"recovery_features",typeof(RegimeRow)},{"recovery_events",typeof(RegimeRow)},
        {"sudden_movement_features",typeof(RegimeRow)},{"sudden_movement_events",typeof(RegimeRow)},
        {"sudden_movement_diagnostics",typeof(RegimeRow)},
        {"market_regime_features",typeof(RegimeRow)},{"market_regime_transitions",typeof(RegimeRow)},
        {"futures_quotes",typeof(DerivativeRow)},{"option_quotes",typeof(DerivativeRow)},
        {"futures_features",typeof(DerivativeRow)},{"options_features",typeof(DerivativeRow)},
        {"derivatives_diagnostics",typeof(DerivativeRow)},
        {"market_depth",typeof(DepthRow)},{"order_book",typeof(BookRow)},{"order_flow",typeof(FlowRow)},
        {"liquidity",typeof(LiquidityRow)},{"events",typeof(EventRow)},{"diagnostics",typeof(DiagnosticRow)}
    };

    public static string Safe(string directory,string name)
    {
        if (!Regex.IsMatch(name,@"\Apart-[a-f0-9]{32}\.parquet\z")) throw new InvalidDataException();
        string path=Path.Combine(directory,name);
        ArchiveManifests.Check(path);
        return path;
    }

    public static async Task<string> Digest(string path,CancellationToken ct)
    {
        await using var stream=File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream,ct));
    }

    private static async Task<long> Verify(string path,Type type,long count,CancellationToken ct)
    {
        await using var reader=await ParquetReader.CreateAsync(path,null,ct);
        var fields=reader.Schema.GetDataFields();
        var expected=type.GetParquetSchema(true).GetDataFields();
        if (!fields.Select(f=>(f.Name,f.ClrType,f.IsNullable)).SequenceEqual(
            expected.Select(f=>(f.Name,f.ClrType,f.IsNullable))))
            throw new InvalidDataException("Archive schema mismatch.");
        long rows=0,bytes=0;
        for(int i=0;i<reader.RowGroupCount;i++)
        {
            using var group=reader.OpenRowGroupReader(i);
            rows+=group.RowCount;
            foreach(var f in fields) bytes+=group.GetMetadata(f)!.MetaData!.TotalUncompressedSize;
        }
        if (count!=rows || count==0) throw new InvalidDataException("Archive row count mismatch.");
        return bytes;
    }

    public async Task<ArchivePart> WriteAsync(string directory,string file,ArchiveRow[] rows,CancellationToken ct)
    {
        var path=Safe(directory,file);
        var temp=path+".partial";
        var codec=new ParquetOptions{CompressionMethod=Enum.Parse<CompressionMethod>(options.Compression)};
        var type=rows[0].GetType();
        await using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true))
        {
            switch(rows[0])
            {
                case RegimeRow: await ParquetSerializer.SerializeAsync(rows.Cast<RegimeRow>(),stream,codec,null,ct); break;
                case DerivativeRow: await ParquetSerializer.SerializeAsync(rows.Cast<DerivativeRow>(),stream,codec,null,ct); break;
                case DepthRow: await ParquetSerializer.SerializeAsync(rows.Cast<DepthRow>(),stream,codec,null,ct); break;
                case BookRow: await ParquetSerializer.SerializeAsync(rows.Cast<BookRow>(),stream,codec,null,ct); break;
                case FlowRow: await ParquetSerializer.SerializeAsync(rows.Cast<FlowRow>(),stream,codec,null,ct); break;
                case LiquidityRow: await ParquetSerializer.SerializeAsync(rows.Cast<LiquidityRow>(),stream,codec,null,ct); break;
                case EventRow: await ParquetSerializer.SerializeAsync(rows.Cast<EventRow>(),stream,codec,null,ct); break;
                case DiagnosticRow: await ParquetSerializer.SerializeAsync(rows.Cast<DiagnosticRow>(),stream,codec,null,ct); break;
                default: throw new InvalidDataException();
            }
            stream.Flush(true);
        }
        long size=await Verify(temp,type,rows.Length,ct);
        var part=new ArchivePart(file,new FileInfo(temp).Length,options.Compression,rows.Length,
            rows.Min(r=>r.TimestampUtc),rows.Max(r=>r.TimestampUtc),rows.Min(r=>r.SequenceNumber),
            rows.Max(r=>r.SequenceNumber),await Digest(temp,ct),size);
        ArchiveManifests.Atomic(path+".receipt",part);
        File.Move(temp,path);
        return part;
    }

    public async Task<ArchiveRow[]> ReadAsync(string directory,ArchiveManifest manifest,ArchivePart part,CancellationToken ct)
    {
        var path=Safe(directory,part.FileName);
        if (new FileInfo(path).Length!=part.FileSize || await Digest(path,ct)!=part.SHA256 ||
            manifest.SchemaVersion!=1 || manifest.ArchiveVersion!=1 || manifest.FeatureVersion!=VersionFor(manifest.Dataset))
            throw new InvalidDataException("Archive integrity mismatch.");
        var type=Types[manifest.Dataset];
        await Verify(path,type,part.Rows,ct);
        async Task<ArchiveRow[]> Load<T>() where T:ArchiveRow,new() =>
            (await ParquetSerializer.DeserializeAsync<T>(path,null,null,ct)).Data.ToArray();
        ArchiveRow[] rows=manifest.Dataset switch
        {
            _ when type==typeof(RegimeRow)=>await Load<RegimeRow>(),
            _ when type==typeof(DerivativeRow)=>await Load<DerivativeRow>(),
            "market_depth"=>await Load<DepthRow>(),
            "order_book"=>await Load<BookRow>(),
            "order_flow"=>await Load<FlowRow>(),
            "liquidity"=>await Load<LiquidityRow>(),
            "events"=>await Load<EventRow>(),
            "diagnostics"=>await Load<DiagnosticRow>(),
            _=>throw new InvalidDataException()
        };
        if(rows.LongLength!=part.Rows || rows.Any(r=>r.TradingDate!=manifest.TradingDate ||
            r.CaptureMode!=manifest.CaptureMode || r.IsSynthetic!=(manifest.CaptureMode=="synthetic") ||
            r.Symbol!="BEL" || r.SessionId!=manifest.SessionId || r.SchemaVersion!=1 ||
            r is RegimeRow g && g.Dataset!=manifest.Dataset || r is DerivativeRow d && d.Dataset!=manifest.Dataset || r is not DepthRow && r.FeatureVersion!=manifest.FeatureVersion ||
            r.AvailableAtUtc<r.ReceivedTimestampUtc || r.ReceivedTimestampUtc<r.ExchangeTimestampUtc))
            throw new InvalidDataException("Partition mismatch.");
        return rows;
    }
}

public sealed class ArchiveManifests(ArchiveOptions options) : IArchiveManifestService
{
    public string Root=>Path.Combine(Path.GetFullPath(options.RootPath),options.CaptureMode,"BEL");
    public static void Check(string path)
    {
        for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))
            if ((Directory.Exists(p)||File.Exists(p)) && File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Archive links prohibited.");
    }

    public string DirectoryFor(ArchiveManifest m)
    {
        if (!ParquetFiles.Types.ContainsKey(m.Dataset) || !Guid.TryParseExact(m.SessionId,"N",out _) ||
            m.CaptureMode!=options.CaptureMode || m.Symbol!="BEL") throw new InvalidDataException();
        var date=DateOnly.ParseExact(m.TradingDate,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        var dir=Path.Combine(Root,$"year={date.Year:D4}",$"month={date.Month:D2}",$"day={date.Day:D2}",m.Dataset,m.SessionId);
        Check(dir);
        return dir;
    }

    public static void Atomic<T>(string file,T value)
    {
        var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(stream,value);
            stream.Flush(true);
        }
        File.Move(tmp,file,true);
    }

    public void Save(string directory,ArchiveManifest manifest)
    {
        if(directory!=DirectoryFor(manifest)) throw new InvalidDataException();
        manifest.UpdatedAtUtc=DateTimeOffset.UtcNow;
        Directory.CreateDirectory(directory);
        Atomic(Path.Combine(directory,"manifest.json"),manifest);
    }

    public IEnumerable<string> Paths()
    {
        Check(Root);
        if(!Directory.Exists(Root)) yield break;
        foreach(var file in Directory.EnumerateFiles(Root,"manifest.json",new EnumerationOptions{
            RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false}))
            yield return file;
    }

    public ArchiveManifest Load(string file)
    {
        Check(file);
        var m=JsonSerializer.Deserialize<ArchiveManifest>(File.ReadAllBytes(file))!;
        if (DirectoryFor(m)!=Path.GetDirectoryName(file)) throw new InvalidDataException();
        return m;
    }

    public IEnumerable<(string Directory,ArchiveManifest Manifest)> Scan()
    {
        foreach(var file in Paths()) yield return (Path.GetDirectoryName(file)!,Load(file));
    }
}
