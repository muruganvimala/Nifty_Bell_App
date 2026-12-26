using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class EfLiveCollectorStatusStore(MarketDataDbContext db) : ILiveCollectorStatusStore
{
    public async Task<LiveCollectorStatusDto?> GetLiveAsync(CancellationToken cancellationToken)
    {
        var status = await db.LiveCollectorStatuses.AsNoTracking().SingleOrDefaultAsync(x => x.Symbol == "NIFTY", cancellationToken);
        return status is null ? null : ToDto(status);
    }

    public async Task SetLiveAsync(LiveCollectorStatusDto value, CancellationToken cancellationToken)
    {
        var entity = await db.LiveCollectorStatuses.SingleOrDefaultAsync(x => x.Symbol == value.Symbol, cancellationToken);
        if (entity is null)
        {
            entity = new MarketLiveCollectorStatus { Symbol = value.Symbol };
            db.LiveCollectorStatuses.Add(entity);
        }
        entity.ConnectionState = value.ConnectionState;
        entity.LastSuccessfulTickUtc = value.LastSuccessfulTickUtc;
        entity.LastFinalizedOneMinuteUtc = value.LastFinalizedOneMinuteUtc;
        entity.LastFinalizedFiveMinuteUtc = value.LastFinalizedFiveMinuteUtc;
        entity.ReconnectionCount = value.ReconnectionCount;
        entity.ProcessingErrors = value.ProcessingErrors;
        entity.MissingDataDetected = value.MissingDataDetected;
        entity.LastGapUtc = value.LastGapUtc;
        entity.Detail = value.Detail;
        entity.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static LiveCollectorStatusDto ToDto(MarketLiveCollectorStatus x) => new(x.ConnectionState, x.Symbol,
        x.LastSuccessfulTickUtc, x.LastFinalizedOneMinuteUtc, x.LastFinalizedFiveMinuteUtc,
        x.ReconnectionCount, x.ProcessingErrors, x.MissingDataDetected, x.LastGapUtc, x.Detail);
}
