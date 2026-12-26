using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class MarketDataDbContext(DbContextOptions<MarketDataDbContext> options) : DbContext(options)
{
    public DbSet<MarketCandle> Candles => Set<MarketCandle>();
    public DbSet<PredictionHistory> Predictions => Set<PredictionHistory>();
    public DbSet<MarketCollectionStatus> CollectionStatuses => Set<MarketCollectionStatus>();
    public DbSet<MarketLiveCollectorStatus> LiveCollectorStatuses => Set<MarketLiveCollectorStatus>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var prediction = modelBuilder.Entity<PredictionHistory>();
        prediction.ToTable("PredictionHistory");
        prediction.Property(x => x.Symbol).HasMaxLength(32);
        prediction.Property(x => x.PredictionClass).HasMaxLength(8);
        prediction.Property(x => x.ModelVersion).HasMaxLength(32);
        prediction.Property(x => x.ModelHash).HasMaxLength(64);
        prediction.Property(x => x.DataQuality).HasMaxLength(128);
        prediction.Property(x => x.VolumeStatus).HasMaxLength(32);
        prediction.HasIndex(x => new { x.Symbol, x.ModelVersion, x.InputCandleTimeUtc }).IsUnique();

        var candle = modelBuilder.Entity<MarketCandle>();
        candle.ToTable("MarketCandles");
        candle.HasKey(x => x.Id);
        candle.Property(x => x.Symbol).HasMaxLength(32).IsRequired();
        candle.Property(x => x.Interval).HasConversion<int>();
        candle.Property(x => x.StartUtc).HasColumnType("datetimeoffset");
        candle.Property(x => x.Open).HasPrecision(18, 4);
        candle.Property(x => x.High).HasPrecision(18, 4);
        candle.Property(x => x.Low).HasPrecision(18, 4);
        candle.Property(x => x.Close).HasPrecision(18, 4);
        candle.Property(x => x.Volume).HasPrecision(20, 4);
        candle.Property(x => x.DataQuality).HasConversion<int>();
        candle.Property(x => x.ObservedTickCount).IsRequired();
        candle.HasIndex(x => new { x.Symbol, x.Interval, x.StartUtc }).IsUnique();
        candle.HasIndex(x => new { x.Symbol, x.Interval, x.StartUtc });

        var status = modelBuilder.Entity<MarketCollectionStatus>();
        status.ToTable("MarketCollectionStatuses");
        status.HasKey(x => new { x.Symbol, x.Interval });
        status.Property(x => x.Symbol).HasMaxLength(32).IsRequired();
        status.Property(x => x.Interval).HasConversion<int>();
        status.Property(x => x.Status).HasMaxLength(24).IsRequired();
        status.Property(x => x.Error).HasMaxLength(512);
        status.Property(x => x.LastSuccessfulUpdateUtc).HasColumnType("datetimeoffset");
        status.Property(x => x.UpdatedAtUtc).HasColumnType("datetimeoffset");

        var live = modelBuilder.Entity<MarketLiveCollectorStatus>();
        live.ToTable("MarketLiveCollectorStatuses");
        live.HasKey(x => x.Symbol);
        live.Property(x => x.Symbol).HasMaxLength(32).IsRequired();
        live.Property(x => x.ConnectionState).HasMaxLength(24).IsRequired();
        live.Property(x => x.Detail).HasMaxLength(512);
        live.Property(x => x.LastSuccessfulTickUtc).HasColumnType("datetimeoffset");
        live.Property(x => x.LastFinalizedOneMinuteUtc).HasColumnType("datetimeoffset");
        live.Property(x => x.LastFinalizedFiveMinuteUtc).HasColumnType("datetimeoffset");
        live.Property(x => x.LastGapUtc).HasColumnType("datetimeoffset");
        live.Property(x => x.UpdatedAtUtc).HasColumnType("datetimeoffset");
    }
}
