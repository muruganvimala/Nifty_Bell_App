using System.Buffers.Binary;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Tests;

public class BelTests
{
    private static readonly DateTimeOffset Open = NseCalendar.Open(new DateOnly(2026,12,24));

    [Fact]
    public void SelectsOnlyNseEquityAndRejectsAmbiguity()
    {
        var equity = new { exch_seg="NSE", symbol="BEL-EQ", name="BEL", instrumenttype="", token="67890" };
        var other = equity with { exch_seg="BSE", token="123" };
        var derivative = equity with { instrumenttype="FUTSTK", token="999" };
        var result = BelUniverse.Resolve(JsonSerializer.SerializeToElement(new[] {other, derivative, equity}));
        Assert.Equal("67890", Assert.Single(result).Token);
        Assert.Throws<InvalidDataException>(() => BelUniverse.Resolve(JsonSerializer.SerializeToElement(new[] {equity,equity})));
        Assert.Throws<InvalidDataException>(() => BelUniverse.Resolve(JsonSerializer.SerializeToElement(new[] {other,derivative})));
    }

    [Theory]
    [InlineData(null,0)]
    [InlineData(-1d,0)]
    [InlineData(0.5,0)]
    [InlineData(0d,1)]
    [InlineData(300d,1)]
    public void EquityNeedsMeasuredWholeShares(double? volume, int expected)
    {
        var start = Open.ToOffset(TimeSpan.FromMinutes(330));
        var root = JsonSerializer.SerializeToElement(new {data = new[] {
            new object?[] { "2026-12-24T09:15:00+05:30", 100,101,98,99,volume } } });
        var bars = SmartApiHistoricalCandleClient.ParseCandles(root,"BEL",CandleInterval.FiveMinutes,
            start,start.AddHours(6),Open.AddDays(1));
        Assert.Equal(expected,bars.Candles.Count);
    }

    [Fact]
    public void QuoteDeltasAndGaps()
    {
        var decoder = new BelQuoteDecoder(new Dictionary<string,string>{{"7","BEL"}},Open.AddMinutes(2));
        var bytes = new byte[123];
        bytes[0]=2; bytes[1]=1; bytes[2]=(byte)'7';
        MarketTick? Quote(int second,long total)
        {
            var time = Open.AddSeconds(second);
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(35),time.ToUnixTimeMilliseconds());
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(43),12345);
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(67),total);
            return decoder.Decode(bytes,time);
        }
        Assert.Null(Quote(121,900)!.IncrementalVolume);
        Assert.Null(Quote(121,900));
        Assert.Equal(4m,Quote(122,904)!.IncrementalVolume);
        Assert.Null(Quote(124,100)!.IncrementalVolume);
        Assert.Null(Quote(301,1000)!.IncrementalVolume);
    }

    [Fact]
    public void OpeningVolumeRequiresObservedPreOpenBaseline()
    {
        var decoder=new BelQuoteDecoder(new Dictionary<string,string>{{"7","BEL"}},Open.AddMinutes(-2));
        byte[] Packet(DateTimeOffset time,long total)
        {
            var bytes=new byte[123];bytes[0]=2;bytes[1]=1;bytes[2]=(byte)'7';
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(35),time.ToUnixTimeMilliseconds());
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(43),12345);
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(67),total);
            return bytes;
        }
        var before=Open.AddSeconds(-10);
        Assert.Null(decoder.Decode(Packet(before,900),before));
        Assert.Equal(900,decoder.LastPreOpenBaseline!.Value.CumulativeVolume);
        var first=Open.AddSeconds(5);
        Assert.Equal(10m,decoder.Decode(Packet(first,910),first)!.IncrementalVolume);
        var noBaseline=new BelQuoteDecoder(new Dictionary<string,string>{{"7","BEL"}},Open.AddMinutes(-2));
        Assert.Null(noBaseline.Decode(Packet(first,910),first)!.IncrementalVolume);
    }

    [Fact]
    public void IndexQuoteAcceptsChangedPriceWithoutProviderSequence()
    {
        var decoder=new BelQuoteDecoder(new Dictionary<string,string>{{"7","PSE"}},Open);
        var bytes=new byte[123];bytes[0]=2;bytes[1]=1;bytes[2]=(byte)'7';
        var time=Open.AddSeconds(10);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(35),time.ToUnixTimeMilliseconds());
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(43),12345);
        var first=decoder.Decode(bytes,time)!;
        Assert.Null(first.SequenceNumber);Assert.Null(first.IncrementalVolume);
        Assert.Null(decoder.Decode(bytes,time));
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(43),12346);
        var changed=decoder.Decode(bytes,time)!;
        Assert.Equal(123.46m,changed.Price);Assert.NotEqual(first.EventId,changed.EventId);
    }

    [Theory]
    [InlineData("BEL")]
    [InlineData("NIFTY")]
    public void RollupOnlyUsesEquityDeltas(string symbol)
    {
        var processor = new MarketTickProcessor(new OneMinuteAggregator(symbol:symbol),new FiveMinuteAggregator());
        for (int i=0; i<5; i++)
        for (int j=0; j<2; j++)
        {
            var time = Open.AddMinutes(i).AddSeconds(j);
            processor.Process(new MarketTick(symbol,time,100,3,$"{i}-{j}"),time);
        }
        var five = Assert.Single(processor.FinalizeDue(Open.AddMinutes(5).AddSeconds(3)).FinalizedCandles,
            x=>x.Interval == CandleInterval.FiveMinutes);
        Assert.Equal(symbol,five.Symbol);
        Assert.Equal(symbol == "BEL" ? 30m : (decimal?)null,five.Volume);
    }

    private sealed class Publisher : IBelPublisher
    {
        public List<BelCompleted> Events { get; } = [];
        public Task PublishAsync(BelCompleted completed,CancellationToken ct)
        {
            Events.Add(completed);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task SavesAndPublishesEachTypeOnlyOnce()
    {
        using var db = new MarketDataDbContext(new DbContextOptionsBuilder<MarketDataDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var publisher = new Publisher();
        var recorder = new BelRecorder(db,publisher,TimeProvider.System);
        var p = new BelPrediction("BEL",true,"DOWN",new(){{"DOWN",.5},{"SIDEWAYS",.3},{"UP",.2}},
            "SUDDEN_FALL_RISK",.7,"BEARISH",[],0,90,110,Open,"BEL-DIRECTION-test","abc","BEL-RISK-test",
            "xyz","HistoricalValidated","Measured",5,null,new());
        for (int i=0;i<2;i++) await recorder.RecordAsync(p,Open.AddMinutes(5),default);
        Assert.Equal(2,db.Predictions.Count());
        Assert.Equal(.7, db.Predictions.Single(x=>x.PredictionClass=="FALL").DownProbability);
        Assert.Equal(new[] {"DIRECTION","SUDDEN_FALL"},publisher.Events.Select(x=>x.ModelType));
        Assert.All(publisher.Events, e=> { Assert.Equal("BEL",e.Symbol); Assert.Equal(p,e.Result); });
    }
}
