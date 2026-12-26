using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Tests;

public sealed class CandleAggregationTests
{
    private static readonly DateTimeOffset BucketStart = new(2026, 12, 24, 3, 45, 0, TimeSpan.Zero);

    [Fact]
    public void FiveMinuteRollupUsesOpenHighLowCloseAndSummedVolume()
    {
        var candles = Enumerable.Range(0, 5).Select(i =>
            new MarketCandle("NIFTY", CandleInterval.OneMinute, BucketStart.AddMinutes(i),
                100 + i, 105 + i, 98 + i, 102 + i, 10, true)).ToArray();

        var result = CandleAggregation.ToFiveMinute(candles);

        Assert.NotNull(result);
        Assert.Equal(100, result.Open);
        Assert.Equal(109, result.High);
        Assert.Equal(98, result.Low);
        Assert.Equal(106, result.Close);
        Assert.Equal(50, result.Volume);
        Assert.Equal(CandleInterval.FiveMinutes, result.Interval);
    }

    [Fact]
    public void RollupRejectsMissingOrNonContiguousMinute()
    {
        var candles = Enumerable.Range(0, 4).Select(i =>
            new MarketCandle("NIFTY", CandleInterval.OneMinute, BucketStart.AddMinutes(i),
                100, 101, 99, 100, 1)).ToArray();

        Assert.Null(CandleAggregation.ToFiveMinute(candles));
    }

    [Fact]
    public void CandleRejectsMisalignedTimestamp()
    {
        Assert.Throws<ArgumentException>(() => new MarketCandle("NIFTY", CandleInterval.FiveMinutes,
            BucketStart.AddMinutes(1), 100, 101, 99, 100, 1));
    }
}
