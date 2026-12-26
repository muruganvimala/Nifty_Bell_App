using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace NiftyPrediction.Tests;

public class BelEarlyWarningTests : IDisposable
{
    private static readonly DateTimeOffset Open = NseCalendar.Open(new DateOnly(2026,12,24));
    private readonly MarketDataDbContext _db = new(new DbContextOptionsBuilder<MarketDataDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly NseCalendar _calendar = new();
    private static MarketCandle Bar(int i, int direction=0, string symbol="BEL", int duration=1,
        decimal? volume=100, bool final=true, CandleDataQuality quality=CandleDataQuality.HistoricalValidated)
        => new(symbol,(CandleInterval)duration,Open.AddMinutes(i),100,
            direction>0?105:101,direction<0?95:99,100+direction*4,volume,final,quality);

    private async Task<IReadOnlyList<BelEarlyWarning>> Run(int elapsed,BelEarlyWarningOptions? options=null)
    {
        await _db.SaveChangesAsync();
        var candles=new EfMarketCandleRepository(_db);
        var pressure=new BelPressureService(candles,_calendar,TimeProvider.System,new());
        var service=new BelEarlyWarningService(candles,pressure,new EfPredictionHistoryStore(_db),
            options??new(),_calendar,TimeProvider.System);
        return await service.SessionAsync(Open.AddMinutes(elapsed),default);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task ScoresBothSidesUsingOnlyCompletedInputs(int sign)
    {
        for(int i=0;i<21;i++) _db.Add(Bar(i));
        _db.Add(Bar(21,sign,volume:300));
        _db.Add(Bar(22,-sign,volume:900));
        foreach(var s in new[]{"NIFTY","BANKNIFTY","PSE"})
        {
            _db.Add(Bar(15,sign,s,5));
            _db.Add(Bar(20,-sign,s,5));
        }
        Assert.Empty(await Run(21));
        var actual=Assert.Single(await Run(22));
        Assert.Equal(10,sign>0?actual.RiseScore:actual.FallScore);
        Assert.Equal(2,sign>0?actual.FallScore:actual.RiseScore);
        Assert.Equal(sign>0?"STRONG_RISE_WARNING":"STRONG_FALL_WARNING",sign>0?actual.RiseLevel:actual.FallLevel);
        Assert.Equal(sign*.04m,actual.Return1m);
        Assert.Equal(sign*.04m,actual.Return3m);
        Assert.Equal(sign*.04m,actual.Return5m);
        Assert.Equal(2m,actual.RelativeVolumeChange);
        Assert.Equal(sign>0?"UP":"DOWN",actual.EmaCross);
        Assert.Equal(actual.EmaCross,actual.VwapCross);
        Assert.Equal(sign*50m,actual.RsiChange);
        Assert.True(actual.RangeExpansion>1);
        Assert.Equal(Open.AddMinutes(15),actual.ContextStartUtc);
        Assert.Equal("Valid",actual.DataQuality);
        Assert.False(actual.OrderBookAvailable);
        Assert.Equal("UNAVAILABLE",actual.CombinedSignal);
        Assert.Equal(actual.FallScore,(await Run(23))[0].FallScore);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("sparse")]
    [InlineData("incomplete")]
    [InlineData("duplicate")]
    [InlineData("zero")]
    public async Task RejectsInvalidPrefixes(string kind)
    {
        for(int i=0;i<25;i++)
        {
            if(i==10 && kind=="missing")continue;
            _db.Add(Bar(i,volume:kind=="zero"?0:i==10&&kind=="null"?null:100,
                final:i!=10||kind!="incomplete",quality:i==10&&kind=="sparse"?
                CandleDataQuality.Sparse:CandleDataQuality.HistoricalValidated));
        }
        if(kind=="duplicate") _db.Add(Bar(10));
        Assert.Empty(await Run(25));
    }

    [Theory]
    [InlineData(110, .5, -1, -1, "SUDDEN_FALL_RISK")]
    [InlineData(110, .49, -1, -1, "NO_TRADE")]
    [InlineData(110, .8, 0, -1, "NO_TRADE")]
    [InlineData(110, .8, -1, 0, "NO_TRADE")]
    [InlineData(112, .8, -1, -1, "UNAVAILABLE")]
    public async Task RequiresAllThreeInputsAtDecisionTime(int recorded,double probability,
        int fiveMove,int minuteMove,string expected)
    {
        for(int i=0;i<111;i++) _db.Add(Bar(i,i==110?minuteMove:0));
        for(int i=0;i<110;i+=5) _db.Add(Bar(i,i==105?fiveMove:0,duration:5));
        _db.Add(new PredictionHistory{Symbol="BEL",ModelVersion="BEL-RISK-test",ModelHash="test",
            PredictionClass="FALL",DownProbability=probability,SidewaysProbability=0,UpProbability=1-probability,
            InputCandleTimeUtc=Open.AddMinutes(105),PredictionTimeUtc=Open.AddMinutes(recorded),
            DataQuality="HistoricalValidated",VolumeStatus="Measured",InferenceDurationMs=2});
        var result=(await Run(111)).Last();
        Assert.Equal(expected,result.CombinedSignal);
        Assert.Equal("PartialContext",result.DataQuality);
        Assert.Equal("Unavailable",result.IndexDirections["PSE"]);
        if(recorded>111) Assert.Null(result.FiveMinuteFallProbability);
    }

    [Fact]
    public async Task VolumeIsStrictAndThresholdsAreConfigurable()
    {
        for(int i=0;i<21;i++) _db.Add(Bar(i));
        _db.Add(Bar(21,volume:200));
        Assert.Equal(0,Assert.Single(await Run(22)).FallScore);
        var opts=new BelEarlyWarningOptions{RelativeVolume=1.5m, Watch=2};
        var result=Assert.Single(await Run(22,opts));
        Assert.Equal("WATCH",result.FallLevel);
        Assert.Equal("WATCH",result.RiseLevel);
        Assert.Throws<InvalidOperationException>(()=>new BelEarlyWarningOptions{Strong=4}.Validate());
    }

    public void Dispose()=>_db.Dispose();
}
