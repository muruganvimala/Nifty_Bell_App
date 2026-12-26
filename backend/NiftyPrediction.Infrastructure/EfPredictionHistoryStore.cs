using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class EfPredictionHistoryStore(MarketDataDbContext db) : IPredictionHistoryStore, IBelRiskReader
{
    public async Task<IReadOnlyList<PredictionHistory>> ReadRiskAsync(DateTimeOffset open,
        DateTimeOffset cutoff, CancellationToken ct) =>
        await db.Predictions.AsNoTracking().Where(x => x.Symbol == "BEL" &&
            x.ModelVersion.StartsWith("BEL-RISK-") && x.InputCandleTimeUtc >= open &&
            x.InputCandleTimeUtc <= cutoff.AddMinutes(-5) && x.PredictionTimeUtc <= cutoff)
            .ToListAsync(ct);

    public async Task<bool> TryInsertAsync(PredictionHistory prediction, CancellationToken token)
    {
        var existing = db.Predictions.Where(x => x.Symbol == prediction.Symbol &&
            x.ModelVersion == prediction.ModelVersion && x.InputCandleTimeUtc == prediction.InputCandleTimeUtc);
        if (await existing.AnyAsync(token)) return false;
        db.Predictions.Add(prediction);
        try
        {
            await db.SaveChangesAsync(token);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // A concurrent writer won the unique-index race.
            db.Entry(prediction).State = EntityState.Detached;
            if (await existing.AnyAsync(token)) return false;
            throw;
        }
    }

    public async Task<IReadOnlyList<PredictionHistory>> ReadAsync(int limit, DateTimeOffset? beforeUtc, CancellationToken token)
    {
        var query = db.Predictions.AsNoTracking().Where(x => x.Symbol == "NIFTY" && x.ModelVersion == "V1");
        if (beforeUtc.HasValue) query = query.Where(x => x.InputCandleTimeUtc < beforeUtc.Value);
        return await query.OrderByDescending(x => x.InputCandleTimeUtc).Take(limit).ToListAsync(token);
    }
}
