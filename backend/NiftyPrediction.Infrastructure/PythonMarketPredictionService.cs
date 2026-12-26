using System.Net.Http.Json;
using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class PythonMarketPredictionService(
    HttpClient httpClient,
    IMarketCandleRepository candleRepository,
    TimeProvider timeProvider, PredictionRecorder? recorder = null, NseCalendar? calendar = null, SessionCoverageMonitor? coverage = null) : IMarketPredictionService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<string> PredictLatestAsync(string symbol, CancellationToken cancellationToken, DateTimeOffset? asOfUtc = null, bool record = true, DateTimeOffset? expectedStart = null)
    {
        if (!string.Equals(symbol, "NIFTY", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(symbol, "NIFTY 50", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only NIFTY 50 predictions are supported.", nameof(symbol));

        var now = timeProvider.GetUtcNow();
        var cutoff = asOfUtc ?? now;
        if (cutoff.Offset != TimeSpan.Zero || cutoff > now)
            throw new ArgumentException("asOfUtc must be a UTC timestamp at or before now.");

        var local = TimeZoneInfo.ConvertTime(cutoff, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        if (!(calendar ?? new NseCalendar()).IsTradingDay(DateOnly.FromDateTime(local.DateTime)))
            throw new InvalidOperationException("No regular NIFTY session on this date.");
        var open = new DateTimeOffset(local.Date.AddHours(9).AddMinutes(15), local.Offset).ToUniversalTime();
        var count = (int)((cutoff - open).Ticks / TimeSpan.FromMinutes(5).Ticks);
        // V1 evaluates the start of the last completed bar (13:20 through 15:20 IST).
        if (count < 50 || count > 74)
            throw new InvalidOperationException("V1 requires 50 contiguous candles and a last start within 13:20-15:20 IST.");
        var last = open.AddMinutes((count - 1) * 5);
        if (expectedStart.HasValue && last != expectedStart.Value)
            throw new InvalidOperationException("The queued live candle has expired.");
        var candles = await candleRepository.GetAsync("NIFTY", CandleInterval.FiveMinutes,
            open, last, cancellationToken);
        var completed = candles.Where(c => c.EndTimeUtc <= cutoff).OrderBy(c => c.StartUtc).ToArray();
        if (!asOfUtc.HasValue)
            coverage?.Check(NseCalendar.Date(open), completed, cutoff);
        if (completed.Length != count)
            throw new InvalidOperationException("Missing or duplicate NIFTY five-minute candles.");
        for (var index = 0; index < count; index++)
        {
            var c = completed[index];
            if (c.Symbol != "NIFTY" || c.Interval != CandleInterval.FiveMinutes ||
                c.StartUtc.Offset != TimeSpan.Zero || c.StartUtc != open.AddMinutes(index * 5))
                throw new InvalidOperationException("Expected unique contiguous five-minute NIFTY candles from session open.");
            if (!c.IsFinal || c.DataQuality is not (CandleDataQuality.Observed or CandleDataQuality.Complete
                    or CandleDataQuality.HistoricalValidated))
                throw new InvalidOperationException("Candle is unfinished or has unaccepted quality.");
            if (c.Low <= 0 || c.Open < c.Low || c.Open > c.High || c.Close < c.Low || c.Close > c.High || c.Volume < 0)
                throw new InvalidOperationException("Invalid NIFTY OHLC or volume.");
        }

        if (!asOfUtc.HasValue && (completed[^1].DataQuality != CandleDataQuality.Complete ||
            completed[^1].ObservedTickCount <= 0))
            throw new InvalidOperationException("Waiting for a completed live five-minute candle.");

        var payload = new PythonPredictionRequest("NIFTY", "V1", completed.Select(c => new PredictionCandleDto(
            c.StartUtc, c.Open, c.High, c.Low, c.Close, c.Volume, c.IsFinal,
            (int)c.DataQuality)).ToArray(), asOfUtc);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        using var response = await httpClient.PostAsJsonAsync("/predict", payload, JsonOptions, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Python inference returned HTTP {(int)response.StatusCode}: {body}");
        timer.Stop();
        ValidateResponse(body);
        if (record && recorder != null)
            await recorder.RecordAsync(body, last, timeProvider.GetUtcNow(), asOfUtc, timer.ElapsedMilliseconds, cancellationToken);
        return body;
    }

    internal static void ValidateResponse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (!root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("modelVersion", out var version) || version.ValueKind != JsonValueKind.String ||
                version.GetString() != "V1" ||
                !root.TryGetProperty("modelHash", out var modelHash) || modelHash.ValueKind != JsonValueKind.String ||
                modelHash.GetString() is not { Length: 64 } hash || !hash.All(Uri.IsHexDigit) ||
                !root.TryGetProperty("timestampUtc", out var timestamp) || timestamp.ValueKind != JsonValueKind.String ||
                !DateTimeOffset.TryParse(timestamp.GetString(), out _))
                throw new JsonException();

            if (status.GetString() == "unavailable") return;
            if (status.GetString() != "available" ||
                !root.TryGetProperty("prediction", out var prediction) || prediction.ValueKind != JsonValueKind.String ||
                prediction.GetString() is not ("DOWN" or "SIDEWAYS" or "UP") ||
                !root.TryGetProperty("probabilities", out var probabilities) || probabilities.ValueKind != JsonValueKind.Object)
                throw new JsonException();

            var names = new[] { "DOWN", "SIDEWAYS", "UP" };
            var sum = 0d;
            foreach (var name in names)
            {
                if (!probabilities.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number ||
                    !value.TryGetDouble(out var number) || !double.IsFinite(number) || number < 0 || number > 1)
                    throw new JsonException();
                sum += number;
            }
            if (probabilities.EnumerateObject().Count() != names.Length || Math.Abs(sum - 1d) > 1e-6)
                throw new JsonException();
        }
        catch (JsonException)
        {
            throw new HttpRequestException("Python inference returned an invalid prediction response.");
        }
    }
}
