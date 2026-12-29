using System.Collections.Concurrent;
using System.Text.Json;
using NiftyPrediction.Application;

namespace NiftyPrediction.Infrastructure;

/// <summary>Atomic, non-secret checkpoint journal. One document per collection identity.</summary>
public sealed class FileHistoricalCheckpointStore : IHistoricalCheckpointStore
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _directory;

    public FileHistoricalCheckpointStore(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A checkpoint directory is required.", nameof(directory));
        _directory = Path.GetFullPath(directory);
    }

    public async Task<HistoricalCollectionCheckpoint?> GetAsync(string collectionKey, CancellationToken cancellationToken)
    {
        ValidateKey(collectionKey);
        var gate = Gates.GetOrAdd(_directory, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var path = PathFor(collectionKey);
            if (!File.Exists(path)) return null;
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return await JsonSerializer.DeserializeAsync<HistoricalCollectionCheckpoint>(stream, JsonOptions, cancellationToken);
        }
        finally { gate.Release(); }
    }

    public async Task<HistoricalCollectionCheckpoint?> GetLatestAsync(CancellationToken cancellationToken)
    {
        var gate = Gates.GetOrAdd(_directory, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!Directory.Exists(_directory)) return null;
            HistoricalCollectionCheckpoint? latest = null;
            foreach (var path in Directory.EnumerateFiles(_directory, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                var candidate = await JsonSerializer.DeserializeAsync<HistoricalCollectionCheckpoint>(stream, JsonOptions, cancellationToken);
                if (candidate is not null && (latest is null || candidate.UpdatedAtUtc > latest.UpdatedAtUtc)) latest = candidate;
            }
            return latest;
        }
        finally { gate.Release(); }
    }

    public async Task SaveAsync(HistoricalCollectionCheckpoint checkpoint, CancellationToken cancellationToken)
    {
        ValidateKey(checkpoint.CollectionKey);
        if (checkpoint.Chunks.Any(x => x.ChunkKey.Length != 64 || x.ChunkKey.Any(c => !Uri.IsHexDigit(c))))
            throw new ArgumentException("Checkpoint contains an invalid chunk identity.", nameof(checkpoint));
        var gate = Gates.GetOrAdd(_directory, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_directory);
            var destination = PathFor(checkpoint.CollectionKey);
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    16 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await JsonSerializer.SerializeAsync(stream, checkpoint, JsonOptions, cancellationToken);
                    await stream.FlushAsync(cancellationToken);
                    stream.Flush(true);
                }
                File.Move(temporary, destination, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { gate.Release(); }
    }

    private string PathFor(string key) => Path.Combine(_directory, key + ".json");
    private static void ValidateKey(string key)
    {
        if (key.Length != 64 || key.Any(c => !Uri.IsHexDigit(c))) throw new ArgumentException("Invalid collection identity.", nameof(key));
    }
}
