using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class EfMarketCollectionStatusStore(MarketDataDbContext db) : IMarketCollectionStatusStore
{
    public async Task<BackfillStatusDto?> GetAsync(CancellationToken cancellationToken)
    {
        var status = await db.CollectionStatuses.AsNoTracking().OrderByDescending(x => x.UpdatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        return status is null ? null : ToDto(status);
    }

    public async Task SetAsync(BackfillStatusDto value, CancellationToken cancellationToken)
    {
        var entity = await db.CollectionStatuses.SingleOrDefaultAsync(
            x => x.Symbol == value.Symbol && x.Interval == value.Interval, cancellationToken);
        if (entity is null)
        {
            entity = new MarketCollectionStatus { Symbol = value.Symbol, Interval = value.Interval };
            db.CollectionStatuses.Add(entity);
        }
        entity.Status = value.Status;
        entity.RequestedFromDate = value.RequestedFromDate;
        entity.RequestedToDate = value.RequestedToDate;
        entity.ProcessedFromDate = value.ProcessedFromDate;
        entity.ProcessedToDate = value.ProcessedToDate;
        entity.InsertedCandles = value.InsertedCandles;
        entity.SkippedDuplicates = value.SkippedDuplicates;
        entity.FailedRequests = value.FailedRequests;
        entity.LastSuccessfulUpdateUtc = value.LastSuccessfulUpdateUtc;
        entity.UpdatedAtUtc = DateTimeOffset.UtcNow;
        entity.Error = value.Error;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static BackfillStatusDto ToDto(MarketCollectionStatus x) => new(x.Status, x.Symbol, x.Interval,
        x.RequestedFromDate, x.RequestedToDate, x.ProcessedFromDate, x.ProcessedToDate,
        x.InsertedCandles, x.SkippedDuplicates, x.FailedRequests, x.LastSuccessfulUpdateUtc, x.Error);
}
