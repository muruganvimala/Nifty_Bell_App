using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class SyncResponseCache(IHistoricalCandleSource source,string directory):IHistoricalCandleSource
{
    private sealed record Entry(string Identity,DateTimeOffset AvailableAtUtc,MarketCandle[] Candles);
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    public async Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument,CandleInterval interval,DateTimeOffset from,DateTimeOffset to,CancellationToken ct)
    {
        var identity=$"AngelOne|{instrument.Symbol}|{instrument.Exchange}|{instrument.Token}|{(int)interval}|{from:O}|{to:O}";
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).ToLowerInvariant();
        var file=Path.Combine(directory,key+".json");
        if(File.Exists(file)&&File.Exists(file+".sha256"))
        {
            var bytes=await File.ReadAllBytesAsync(file,ct);
            if(Convert.ToHexString(SHA256.HashData(bytes))!=await File.ReadAllTextAsync(file+".sha256",ct))throw new InvalidDataException("Recovery response cache integrity failure.");
            var entry=JsonSerializer.Deserialize<Entry>(bytes,Json)!;
            if(entry.Identity!=identity)throw new InvalidDataException("Recovery response provenance mismatch.");
            return entry.Candles;
        }
        var response=await source.GetAsync(instrument,interval,from,to,ct);
        var rows=response.Where(c=>c.StartUtc>=from&&c.EndTimeUtc<=to).OrderBy(c=>c.StartUtc).ToArray();
        var expected=HistoricalCandleBackfillService.ExpectedStarts(instrument.Symbol,interval,NseCalendar.Date(from),NseCalendar.Date(to)).Where(t=>t>=from&&t.AddMinutes((int)interval)<=to).ToArray();
        if(rows.Select(c=>c.StartUtc).SequenceEqual(expected))
        {
            Directory.CreateDirectory(directory);
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new Entry(identity,DateTimeOffset.UtcNow,rows),Json);
            var temp=file+".tmp";await File.WriteAllBytesAsync(temp,bytes,ct);File.Move(temp,file,true);
            await File.WriteAllTextAsync(file+".sha256",Convert.ToHexString(SHA256.HashData(bytes)),ct);
        }
        return rows;
    }
}
