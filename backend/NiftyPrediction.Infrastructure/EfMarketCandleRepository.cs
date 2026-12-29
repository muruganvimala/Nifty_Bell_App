using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class EfMarketCandleRepository(MarketDataDbContext db) : IMarketCandleRepository
{
    public async Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol, CandleInterval interval,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        if (fromUtc.Offset != TimeSpan.Zero || toUtc.Offset != TimeSpan.Zero || fromUtc > toUtc)
            throw new ArgumentException("A valid UTC date range is required.");
        return await db.Candles.AsNoTracking()
            .Where(x => x.Symbol == symbol && x.Interval == interval && x.StartUtc >= fromUtc && x.StartUtc <= toUtc)
            .OrderBy(x => x.StartUtc).ToListAsync(cancellationToken);
    }

    public Task<MarketCandle?> GetLatestAsync(string symbol, CandleInterval interval, CancellationToken cancellationToken) =>
        db.Candles.AsNoTracking().Where(x => x.Symbol == symbol && x.Interval == interval)
            .OrderByDescending(x => x.StartUtc).FirstOrDefaultAsync(cancellationToken);

    public async Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> candles, CancellationToken cancellationToken)
    {
        if (candles.Count == 0) return new CandleUpsertResult(0, 0);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var inserted = 0;
        var skipped = 0;
        foreach (var group in candles.GroupBy(x => new { x.Symbol, x.Interval }))
        {
            var fromUtc = group.Min(x => x.StartUtc);
            var toUtc = group.Max(x => x.StartUtc);
            var existing = await db.Candles.AsNoTracking()
                .Where(x => x.Symbol == group.Key.Symbol && x.Interval == group.Key.Interval &&
                    x.StartUtc >= fromUtc && x.StartUtc <= toUtc)
                .Select(x => x.StartUtc).ToListAsync(cancellationToken);
            var seen = existing.ToHashSet();
            var additions = new List<MarketCandle>();
            foreach (var candle in group.OrderBy(x => x.StartUtc))
            {
                if (seen.Add(candle.StartUtc)) additions.Add(candle);
                else skipped++;
            }
            db.Candles.AddRange(additions);
            inserted += additions.Count;
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        foreach (var entry in db.ChangeTracker.Entries<MarketCandle>().ToArray()) entry.State = EntityState.Detached;
        return new CandleUpsertResult(inserted, skipped);
    }
}
