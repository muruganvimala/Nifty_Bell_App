using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NiftyPrediction.Application;

namespace NiftyPrediction.Infrastructure;

public sealed class FileHistoricalRawResponseArchive(string directory) : IHistoricalRawResponseArchive
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _directory = Path.GetFullPath(directory);

    public async Task ArchiveAsync(HistoricalRawResponse response, CancellationToken cancellationToken)
    {
        if (response.Provider != "AngelOneSmartAPI" || response.EndpointPath != "/rest/secure/angelbroking/historical/v1/getCandleData" ||
            string.IsNullOrWhiteSpace(response.RawJson)) throw new ArgumentException("Invalid historical response archive record.", nameof(response));
        var contentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{response.Symbol}|{(int)response.Interval}|{response.RequestedFrom:O}|{response.RequestedTo:O}|{response.RawJson}"))).ToLowerInvariant();
        var day = NsePredictionDay(response.ReceivedAtUtc);
        var target = Path.Combine(_directory, day, response.Symbol, ((int)response.Interval).ToString(), contentHash + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) return;
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                32 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, response, Options, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(true);
            }
            try { File.Move(temporary, target, false); }
            catch (IOException) when (File.Exists(target)) { File.Delete(temporary); }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static string NsePredictionDay(DateTimeOffset value)
    {
        TimeZoneInfo india;
        try { india = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (TimeZoneNotFoundException) { india = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
        return TimeZoneInfo.ConvertTime(value, india).ToString("yyyy-MM-dd");
    }
}
