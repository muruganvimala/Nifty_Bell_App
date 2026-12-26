using System.Buffers.Binary;
using System.Text;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed class LiveCandleAggregationTests
{
    private static DateTimeOffset Ist(int day, int hour, int minute, int second = 0) =>
        new DateTimeOffset(2026, 12, day, hour, minute, second, TimeSpan.FromHours(5.5)).ToUniversalTime();

    [Fact]
    public void SmartApiLtpBinaryPacketParsesPriceTimestampSequenceAndNoVolume()
    {
        var bytes = new byte[SmartApiBinaryTickParser.LtpPacketLength];
        bytes[0] = 1;
        bytes[1] = 1;
        Encoding.UTF8.GetBytes("99926000").CopyTo(bytes, 2);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(27, 8), 44);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(35, 8), Ist(24, 9, 15).ToUnixTimeMilliseconds());
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(43, 8), 246_789_00);

        var tick = SmartApiBinaryTickParser.Parse(bytes, "99926000");

        Assert.NotNull(tick);
        Assert.Equal(246_789m, tick.Price);
        Assert.Null(tick.IncrementalVolume);
        Assert.Equal(44, tick.SequenceNumber);
        Assert.Equal(Ist(24, 9, 15), tick.TimestampUtc);
    }

    [Fact]
    public void ParserRejectsShortPacketAndIgnoresDifferentToken()
    {
        Assert.Throws<InvalidDataException>(() => SmartApiBinaryTickParser.Parse(new byte[12], "99926000"));
        var bytes = new byte[SmartApiBinaryTickParser.LtpPacketLength];
        bytes[0] = 1;
        bytes[1] = 1;
        Encoding.UTF8.GetBytes("12345").CopyTo(bytes, 2);
        Assert.Null(SmartApiBinaryTickParser.Parse(bytes, "99926000"));
    }

    [Fact]
    public void SubscriptionUsesNseCashLtpModeForResolvedToken()
    {
        using var document = System.Text.Json.JsonDocument.Parse(
            SmartApiWebSocketProtocol.BuildNiftyLtpSubscription("verified-token"));
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("action").GetInt32());
        Assert.Equal(1, root.GetProperty("params").GetProperty("mode").GetInt32());
        var subscription = root.GetProperty("params").GetProperty("tokenList")[0];
        Assert.Equal(1, subscription.GetProperty("exchangeType").GetInt32());
        Assert.Equal("verified-token", subscription.GetProperty("tokens")[0].GetString());
    }

    [Fact]
    public void OneMinuteAggregatorOrdersTicksDeduplicatesAndFinalizesWithNullVolume()
    {
        var aggregator = new OneMinuteAggregator();
        var first = Tick(10, 100, "a", 1);
        var result1 = aggregator.Process(first, Ist(24, 9, 15, 11));
        aggregator.Process(Tick(20, 102, "b", 2), Ist(24, 9, 15, 21));
        var outOfOrder = aggregator.Process(Tick(15, 99, "c", 3), Ist(24, 9, 15, 22));
        var duplicate = aggregator.Process(first, Ist(24, 9, 15, 23));
        var finalized = aggregator.FinalizeDue(Ist(24, 9, 16, 5));

        Assert.True(result1.Accepted);
        Assert.True(outOfOrder.OutOfOrder);
        Assert.True(duplicate.Duplicate);
        var candle = Assert.Single(finalized);
        Assert.Equal(100, candle.Open);
        Assert.Equal(102, candle.High);
        Assert.Equal(99, candle.Low);
        Assert.Equal(102, candle.Close);
        Assert.Null(candle.Volume);
        Assert.Equal(3, candle.ObservedTickCount);
        Assert.True(candle.IsFinal);
    }

    [Fact]
    public void OneMinuteAggregatorRejectsOutsideSessionAndLateTick()
    {
        var aggregator = new OneMinuteAggregator();
        Assert.True(aggregator.Process(Tick(0, 100, "premarket", 1, 9, 14), Ist(24, 9, 14, 1)).OutsideSession);
        var saturdayTick = new MarketTick("NIFTY", new DateTimeOffset(2026, 12, 26, 9, 15, 0,
            TimeSpan.FromHours(5.5)).ToUniversalTime(), 100, null, "weekend", 2);
        Assert.True(aggregator.Process(saturdayTick, saturdayTick.TimestampUtc.AddSeconds(1)).OutsideSession);
        Assert.True(aggregator.Process(Tick(0, 100, "closing", 3, 15, 30), Ist(24, 15, 30, 1)).OutsideSession);
        aggregator.Process(Tick(5, 100, "in-session", 2), Ist(24, 9, 15, 6));
        aggregator.FinalizeDue(Ist(24, 9, 16, 5));
        var late = aggregator.Process(Tick(30, 101, "late", 4), Ist(24, 9, 16, 6));
        Assert.True(late.OutOfOrder);
    }

    [Fact]
    public void PriorSessionPacketDoesNotAdvanceLiveStatusOrCreateCandles()
    {
        var processor = new MarketTickProcessor(new OneMinuteAggregator(), new FiveMinuteAggregator());
        var result = processor.Process(Tick(5, 100, "cached", 1), Ist(26, 0, 2));
        Assert.True(result.Tick.OutsideSession);
        Assert.Null(processor.LastAcceptedTickUtc);
        Assert.Empty(processor.Flush(Ist(26, 0, 3)).FinalizedCandles);
    }

    [Fact]
    public void OneMinuteAggregatorMarksElapsedEmptyMinutesAsMissing()
    {
        var aggregator = new OneMinuteAggregator();
        aggregator.Process(Tick(5, 100, "first", 1), Ist(24, 9, 15, 6));
        aggregator.FinalizeDue(Ist(24, 9, 16, 5));
        aggregator.FinalizeDue(Ist(24, 9, 17, 5));

        Assert.Equal(1, aggregator.MissingMinuteCount);
        Assert.Equal(Ist(24, 9, 16), aggregator.LastGapUtc);
    }

    [Theory]
    [InlineData(1, CandleDataQuality.Sparse)]
    [InlineData(2, CandleDataQuality.Complete)]
    public void RollupWaitsForFinalMinuteGraceAndPreservesQuality(int lastTicks, CandleDataQuality expected)
    {
        var processor = new MarketTickProcessor(new OneMinuteAggregator(), new FiveMinuteAggregator());
        for (int i = 0; i < 5; i++)
        for (int j = 0; j < (i == 4 ? lastTicks : 2); j++)
        {
            var tick = Tick(10 + j, 100 + i, $"{i}-{j}", i * 2 + j, 9, 15 + i);
            processor.Process(tick, tick.TimestampUtc);
        }
        var early = processor.FinalizeDue(Ist(24, 9, 20, 1));
        Assert.False(early.MissingDataDetected);
        Assert.DoesNotContain(early.FinalizedCandles, c => c.Interval == CandleInterval.FiveMinutes);
        var final = processor.FinalizeDue(Ist(24, 9, 20, 2));
        var bar = Assert.Single(final.FinalizedCandles.Where(c => c.Interval == CandleInterval.FiveMinutes));
        Assert.Equal(expected, bar.DataQuality);
        Assert.Null(bar.Volume);
        Assert.True(bar.IsFinal);
    }

    [Fact]
    public void FiveMinuteAggregatorWaitsForClosingBoundaryAndRequiresAllMinutes()
    {
        var aggregator = new FiveMinuteAggregator();
        FiveMinuteAggregationResult result = new(null, false, null);
        for (var minute = 0; minute < 5; minute++)
        {
            var start = Ist(24, 9, 15).AddMinutes(minute);
            var candle = new MarketCandle("NIFTY", CandleInterval.OneMinute, start, 100 + minute,
                105 + minute, 98 + minute, 102 + minute, null, true, CandleDataQuality.Observed, 2);
            result = aggregator.AddFinalizedMinute(candle, minute == 4 ? Ist(24, 9, 19, 59) : start.AddMinutes(1));
        }
        Assert.Null(result.Candle);
        var finalized = aggregator.FlushExpired(Ist(24, 9, 20, 1)).Candle;
        Assert.NotNull(finalized);
        Assert.Equal(Ist(24, 9, 15), finalized.StartUtc);
        Assert.Equal(100, finalized.Open);
        Assert.Equal(109, finalized.High);
        Assert.Equal(98, finalized.Low);
        Assert.Equal(106, finalized.Close);
        Assert.Null(finalized.Volume);
        Assert.Equal(10, finalized.ObservedTickCount);
    }

    [Fact]
    public void FiveMinuteAggregatorMarksMissingConstituentWithoutFabricatingCandle()
    {
        var aggregator = new FiveMinuteAggregator();
        foreach (var minute in new[] { 0, 1, 3, 4 })
        {
            var start = Ist(24, 9, 15).AddMinutes(minute);
            aggregator.AddFinalizedMinute(new MarketCandle("NIFTY", CandleInterval.OneMinute, start,
                100, 101, 99, 100, null), start.AddMinutes(1));
        }
        var nextBucketMinute = new MarketCandle("NIFTY", CandleInterval.OneMinute, Ist(24, 9, 20),
            100, 101, 99, 100, null);
        var result = aggregator.AddFinalizedMinute(nextBucketMinute, Ist(24, 9, 21));
        Assert.True(result.MissingConstituent);
        Assert.Null(result.Candle);
    }

    [Fact]
    public async Task PersistRetryRetainsBatchUntilDatabaseRecovers()
    {
        var persistence = new LiveCandlePersistence(new NoWaitDelay(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<LiveCandlePersistence>.Instance);
        var attempts = 0;
        var candle = new MarketCandle("NIFTY", CandleInterval.OneMinute, Ist(24, 9, 15), 100, 101, 99, 100, null);

        await persistence.PersistWithRetryAsync(new[] { candle }, (_, _) =>
        {
            attempts++;
            if (attempts == 1) throw new InvalidOperationException("simulated database failure");
            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(2, attempts);
    }

    [Fact]
    public void ReconnectBackoffDoublesAndHonorsConfiguredMaximum()
    {
        Assert.Equal(2, ReconnectBackoffPolicy.NextDelaySeconds(1, 60));
        Assert.Equal(4, ReconnectBackoffPolicy.NextDelaySeconds(2, 60));
        Assert.Equal(10, ReconnectBackoffPolicy.NextDelaySeconds(8, 10));
    }

    private static MarketTick Tick(int seconds, decimal price, string id, long sequence, int hour = 9, int minute = 15) =>
        new("NIFTY", Ist(24, hour, minute, seconds), price, null, id, sequence);

    private sealed class NoWaitDelay : IRetryDelay
    {
        public Task WaitAsync(int attempt, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
