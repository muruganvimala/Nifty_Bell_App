using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Tests;

public class BelPressureTests
{
    private static readonly DateTimeOffset Open = NseCalendar.Open(new DateOnly(2026,12,24));

    private static MarketCandle Bar(int i, decimal o=100, decimal h=101, decimal l=99, decimal c=100,
        decimal? v=100, string symbol="BEL", bool final=true, CandleDataQuality quality=CandleDataQuality.HistoricalValidated)
        => new(symbol,CandleInterval.FiveMinutes,Open.AddMinutes(i*5),o,h,l,c,v,final,quality);

    private sealed class Store : IMarketCandleRepository
    {
        public List<MarketCandle> Rows { get; } = Enumerable.Range(0,22).Select(i=>Bar(i)).ToList();
        public Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol, CandleInterval interval,
            DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MarketCandle>>(Rows.Where(b=>b.Symbol == symbol &&
                b.Interval == interval && b.StartUtc >= fromUtc && b.StartUtc <= toUtc).OrderBy(b=>b.StartUtc).ToArray());
        public Task<MarketCandle?> GetLatestAsync(string symbol,CandleInterval interval,CancellationToken ct)
            => throw new NotSupportedException();
        public Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> bars,CancellationToken ct)
            => throw new NotSupportedException();
    }
    private readonly Store _store = new();
    private Task<BelPressureDto> Run(int count=22) =>
        new BelPressureService(_store,new NseCalendar(),TimeProvider.System,new BelPressureOptions())
            .AnalyzeAsync(Open.AddMinutes(5*count),default);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NinePointScoresAndNoLookAhead(bool up)
    {
        _store.Rows[21] = up ? Bar(21,100,105,100,104,301) : Bar(21,100,100,95,96,301);
        foreach (var s in new[]{"PSE","BANKNIFTY","NIFTY"})
            _store.Rows.Add(Bar(21,c:up ? 101 : 99,symbol:s,v:null));
        _store.Rows.Add(up ? Bar(22,104,107,102,106,150) : Bar(22,96,98,93,94,150));
        var first = await Run();
        Assert.Equal(9,up ? first.BuyingPressureScore : first.SellingPressureScore);
        Assert.Equal(2,up ? first.SellingPressureScore : first.BuyingPressureScore);
        Assert.Equal(up ? "InstitutionalBuyingPressure" : "InstitutionalSellingPressure",first.PressureSignal);
        Assert.Equal(up ? "Bullish" : "Bearish",first.MarketConfirmation);
        Assert.Equal(up ? "PendingBreakout" : "PendingBreakdown",first.BreakoutStatus);
        Assert.Equal("None",first.TrapType);
        Assert.Equal(7,first.TriggeredConditions.Length);
        Assert.False(first.IsTradeCandidate);
        var next = await Run(23);
        Assert.Equal(up ? "GenuineBreakout" : "GenuineBreakdown",next.BreakoutStatus);
        Assert.Equal(up ? 101m : 99m,next.TestedLevel);
        Assert.Equal(6,next.BreakoutConditions.Length);
    }

    [Fact]
    public async Task BullTrapRequiresIncreasedRedBarVolume()
    {
        _store.Rows[20] = Bar(20,100,106,99,102,200);
        _store.Rows[21] = Bar(21,102,103,97,98,300);
        var result = await Run();
        Assert.Equal("BullTrap",result.TrapType);
        Assert.Contains("LostVWAP",result.TrapConditions);
        Assert.Equal(1m,result.TrapConfidence);
        _store.Rows[21] = Bar(21,102,103,97,98,200);
        Assert.Equal("None",(await Run()).TrapType);
    }

    [Fact]
    public async Task BearTrapRequiresVwapReclaim()
    {
        _store.Rows[20] = Bar(20,100,101,94,98,300);
        _store.Rows[21] = Bar(21,98,103,97,102,150);
        var result = await Run();
        Assert.Equal("BearTrap",result.TrapType);
        Assert.Contains("VWAPReclaimed",result.TrapConditions);
        _store.Rows[21] = Bar(21,98,101,97,99.1m,150);
        Assert.Equal("None",(await Run()).TrapType);
    }

    [Fact]
    public async Task VolumeAtTwiceAverageIsInsufficient()
    {
        _store.Rows[20] = Bar(20,100,105,100,104,200);
        _store.Rows[21] = Bar(21,104,107,102,106,100);
        Assert.Equal("UnconfirmedBreakout",(await Run()).BreakoutStatus);
        _store.Rows[20] = Bar(20);
        _store.Rows[21] = Bar(21,v:200);
        var result = await Run();
        Assert.Equal(0,result.BuyingPressureScore);
        Assert.Equal("PartialContext",result.DataQuality);
        Assert.Equal("Unavailable",result.MarketConfirmation);
        Assert.Equal(50m,result.Rsi);
    }

    [Fact]
    public async Task RejectsBadSession()
    {
        foreach (var bad in new[] {Bar(10,v:null),Bar(10,v:1.5m),Bar(10,final:false),
            Bar(10,quality:CandleDataQuality.Unknown),Bar(11)})
        {
            _store.Rows[10] = bad;
            await Assert.ThrowsAsync<ArgumentException>(()=>Run());
        }
        _store.Rows.RemoveAt(10);
        await Assert.ThrowsAsync<ArgumentException>(()=>Run());
        await Assert.ThrowsAsync<ArgumentException>(()=>Run(21));
    }

    [Fact]
    public void ConfigurableBands()
    {
        var o = new BelPressureOptions();
        Assert.Equal(new[]{"Neutral","Neutral","Neutral","Watch","Watch","Strong","Strong","Extreme","Extreme","Extreme"},
            Enumerable.Range(0,10).Select(o.Classify));
        Assert.Equal("Strong",new BelPressureOptions{Extreme=8}.Classify(7));
        Assert.Throws<InvalidOperationException>(()=>new BelPressureOptions{Strong=3}.Validate());
    }
}
