using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class ArchiveRecoveryService(ArchiveManifests manifests,IParquetArchiveReader reader,
    BelMarketDataArchiveService queue)
{
    public FileStream Lock(string id)
    {
        if (!Guid.TryParseExact(id,"N",out _)) throw new InvalidDataException();
        var path=Path.Combine(manifests.Root,id+".lock");
        ArchiveManifests.Check(path);
        return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }

    public async Task VerifyAsync(CancellationToken ct)
    {
        int problems=0;
        foreach(string path in manifests.Paths())
        {
            ct.ThrowIfCancellationRequested();
            ArchiveManifest m;
            try { m=manifests.Load(path); }
            catch(Exception) { problems++; continue; }
            FileStream lease;
            try { lease=Lock(m.SessionId); }
            catch(IOException) { continue; } // active writer
            using(lease)
            {
                var dir=Path.GetDirectoryName(path)!;
                try
                {
                    m=manifests.Load(path);
                    bool incomplete=Directory.EnumerateFiles(dir).Any(f=>f.EndsWith(".partial")||f.EndsWith(".tmp"));
                    var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach(var part in m.Files)
                    {
                        if (!names.Add(part.FileName)) throw new InvalidDataException();
                        await reader.ReadAsync(dir,m,part,ct);
                    }
                    foreach(var orphan in Directory.EnumerateFiles(dir,"*.parquet").OrderBy(File.GetCreationTimeUtc))
                    {
                        if(!names.Add(Path.GetFileName(orphan))) continue;
                        ArchiveManifests.Check(orphan+".receipt");
                        var part=JsonSerializer.Deserialize<ArchivePart>(File.ReadAllBytes(orphan+".receipt"))!;
                        if (part.FileName!=Path.GetFileName(orphan)) throw new InvalidDataException();
                        await reader.ReadAsync(dir,m,part,ct);
                        m.Files.Add(part);
                        incomplete=true;
                    }
                    if (incomplete || m.CompletionStatus=="WRITING")
                    {
                        if (m.CompletionStatus!="CORRUPTED") m.CompletionStatus="INCOMPLETE";
                        manifests.Save(dir,m);
                    }
                    if (m.CompletionStatus!="COMPLETED") problems++;
                }
                catch(Exception) when(!ct.IsCancellationRequested)
                {
                    m.CompletionStatus="CORRUPTED";
                    manifests.Save(dir,m);
                    problems++;
                }
            }
        }
        queue.Problems=problems;
        Interlocked.Exchange(ref queue.Verified,DateTimeOffset.UtcNow.UtcTicks);
    }
}
