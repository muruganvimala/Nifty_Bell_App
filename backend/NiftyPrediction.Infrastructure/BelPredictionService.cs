using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class BelPredictionService(HttpClient http, IMarketCandleRepository candles,
    NseCalendar calendar, TimeProvider clock, BelRecorder recorder) : IBelPredictionService
{
    public async Task<BelPrediction> PredictAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        var day = NseCalendar.Date(cutoff);
        var open = NseCalendar.Open(day);
        if (!calendar.IsTradingDay(day) || cutoff.Offset != TimeSpan.Zero || cutoff > clock.GetUtcNow()
            || cutoff < open.AddMinutes(5) || cutoff > NseCalendar.Close(day))
            throw new ArgumentException("Supply a past UTC cutoff within a trading session.");
        var count = (int)(cutoff - open).TotalMinutes / 5;
        var latest = open.AddMinutes(5 * (count - 1));
        var input = new List<MarketCandle>();
        foreach (var symbol in new[] { "BEL", "NIFTY", "BANKNIFTY", "PSE", "DEFENCE" })
        {
            var bars = await candles.GetAsync(symbol, CandleInterval.FiveMinutes, open, latest, ct);
            if (symbol == "BEL" && (bars.Count != count || bars.Where((b, i) =>
                b.StartUtc != open.AddMinutes(i * 5) || b.StartUtc.Offset != TimeSpan.Zero ||
                !b.IsFinal || b.Volume is null or < 0 || b.Volume % 1 != 0 ||
                b.DataQuality is not (CandleDataQuality.HistoricalValidated or CandleDataQuality.Complete)).Any()))
                throw new ArgumentException("BEL requires continuous completed bars with measured volume from session open.");
            input.AddRange(bars);
        }
        using var response = await http.PostAsJsonAsync("bel/intraday", new {
            asOfUtc = cutoff, candles = input.Select(b => new {
                b.Symbol, timestamp = b.StartUtc, b.Open, b.High, b.Low, b.Close, b.Volume,
                final = b.IsFinal, quality = (int)b.DataQuality })
        }, ct);
        if ((int)response.StatusCode == 422)
            throw new ArgumentException("Insufficient BEL warm-up or invalid session inputs.");
        response.EnsureSuccessStatusCode();
        var p = await response.Content.ReadFromJsonAsync<BelPrediction>(ct);
        if (p == null || p.LatestCandleUtc != latest || p.Symbol != "BEL" || !p.Experimental ||
            p.VolumeStatus != "Measured" || p.DataQuality is not ("HistoricalValidated" or "ValidatedWithLive") ||
            p.DirectionProbabilities is not { Count: 3 } d ||
            new[] { "DOWN", "SIDEWAYS", "UP" }.Any(k => !d.TryGetValue(k, out var v) || !(v >= 0 && v <= 1)) ||
            Math.Abs(d.Values.Sum()-1) > 1e-6 || p.DirectionPrediction == null ||
            !d.TryGetValue(p.DirectionPrediction, out var best) || best != d.Values.Max() ||
            !(p.SuddenFallProbability >= 0 && p.SuddenFallProbability <= 1) ||
            p.SuddenFallPrediction != (p.SuddenFallProbability >= .5 ? "SUDDEN_FALL_RISK" : "NORMAL") ||
            !ValidId("DIRECTION",p.DirectionModelVersion,p.DirectionModelHash) ||
            !ValidId("RISK",p.RiskModelVersion,p.RiskModelHash))
            throw new InvalidDataException("Invalid BEL inference response.");
        await recorder.RecordAsync(p, cutoff, ct);
        return p;
    }

    private static bool ValidId(string type, string version, string hash) =>
        hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit) && version == $"BEL-{type}-{hash[..16]}";
}

public sealed class BelRecorder(MarketDataDbContext db, IBelPublisher publisher, TimeProvider clock)
{
    public async Task RecordAsync(BelPrediction p, DateTimeOffset cutoff, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        PredictionHistory Row(string version, string hash, string label, double down, double sideways, double up) =>
            new() { Symbol = "BEL", ModelVersion = version, ModelHash = hash, PredictionClass = label,
                DownProbability = down, SidewaysProbability = sideways, UpProbability = up,
                InputCandleTimeUtc = p.LatestCandleUtc, PredictionTimeUtc = now, AsOfUtc = cutoff,
                VolumeStatus = p.VolumeStatus, DataQuality = p.DataQuality, InferenceDurationMs = p.InferenceLatencyMs };
        var d = p.DirectionProbabilities;
        var pair = new[] {
            Row(p.DirectionModelVersion,p.DirectionModelHash,p.DirectionPrediction,d["DOWN"],d["SIDEWAYS"],d["UP"]),
            // Binary model uses the two end slots for fall and complement. SQL class length is 8.
            Row(p.RiskModelVersion,p.RiskModelHash,p.SuddenFallPrediction == "NORMAL" ? "NORMAL" : "FALL",
                p.SuddenFallProbability,0,1-p.SuddenFallProbability) };
        for (var attempt = 0; ; attempt++)
        {
            var existing = await db.Predictions.AsNoTracking().Where(x => x.Symbol == "BEL" &&
                x.InputCandleTimeUtc == p.LatestCandleUtc).Select(x => x.ModelVersion).ToListAsync(ct);
            var pending = pair.Where(x => !existing.Contains(x.ModelVersion)).ToList();
            if (pending.Count == 0) return;
            db.Predictions.AddRange(pending);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (attempt == 0 && ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                foreach (var row in pending) db.Entry(row).State = EntityState.Detached;
                continue;
            }
            foreach (var row in pending)
                await publisher.PublishAsync(new BelCompleted("BEL", row == pair[0] ? "DIRECTION" : "SUDDEN_FALL",
                    row.ModelVersion, p), ct);
            return;
        }
    }
}
