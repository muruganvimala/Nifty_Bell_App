using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public class EffectiveCalendarTests
{
    [Theory]
    [InlineData("2026-07-31",375,375)]
    [InlineData("2026-08-03",360,385)]
    [InlineData("2026-12-04",360,385)]
    [InlineData("2026-12-07",375,390)]
    public void Boundaries(string date,int cash,int futures)
    {
        var day=DateOnly.Parse(date);
        var start=DateTimeOffset.Parse(date+"T03:45:00Z");
        Assert.Equal(start,NseCalendar.Open(day));
        Assert.Equal(start.AddMinutes(cash),NseCalendar.Close(day));
        Assert.Equal(start.AddMinutes(375),NseCalendar.Close(day,"NIFTY"));
        Assert.Equal(start.AddMinutes(futures),NseCalendar.FuturesClose(day));
        foreach(var step in new[]{1,5})
        {
            var end=start.AddMinutes(cash);
            var rows=new[]{end.AddMinutes(-step),end,end.AddMinutes(10)}
                .Select(t=>new object[]{t.ToString("O"),10,11,9,10,5});
            var result=SmartApiHistoricalCandleClient.ParseCandles(JsonSerializer.SerializeToElement(new {data=rows}),
                "BEL",(CandleInterval)step,start,start.AddMinutes(375),start.AddHours(8));
            Assert.Equal(end,Assert.Single(result.Candles).EndTimeUtc);
            Assert.Equal(2,result.Diagnostics.OutOfSession);
        }
    }

    [Fact]
    public void EligibilityExpiryAndUnknown()
    {
        var d=new DateOnly(2026,8,3);
        Assert.Null(NseCalendar.ContinuousEnd(d,"OTHER"));
        Assert.Equal(NseCalendar.Open(d).AddMinutes(375),NseCalendar.ContinuousEnd(d,"OTHER",false));
        Assert.Equal(NseCalendar.Open(d).AddMinutes(360),NseCalendar.ContinuousEnd(d,"OTHER",true));
        Assert.Null(NseCalendar.Auction(d,null));
        Assert.Equal(NseCalendar.Open(d).AddMinutes(365),NseCalendar.Auction(d,true)!.Value.Start);
        d=new(2026,12,8);
        Assert.Equal(NseCalendar.Open(d).AddMinutes(375),NseCalendar.DerivativeEnd(d,true,d));
        Assert.Equal(NseCalendar.Open(d).AddMinutes(390),NseCalendar.DerivativeEnd(d,false,d));
        Assert.Null(NseCalendar.DerivativeEnd(d,true,null));
        Assert.Equal(55,NseCalendar.Minutes(new(2026,11,8)));
        Assert.Equal(0,NseCalendar.Minutes(new(2027,1,26)));
        Assert.False(NseCalendar.Known(new(2027,10,29)));
        Assert.False(NseCalendar.Known(new(2028,1,3)));
        Assert.Null(new NseCalendar().Previous(new(2027,11,1)));
    }

    static MarketCandle[] Bars(DateOnly d,int n)=>Enumerable.Range(0,n).Select(i=>
        new MarketCandle("BEL",CandleInterval.OneMinute,NseCalendar.Open(d).AddMinutes(i),
            400,401,399,400,100,true,CandleDataQuality.HistoricalValidated)).ToArray();

    [Fact]
    public void ShortReferencesAndCausalReplay()
    {
        var calendar=new NseCalendar();
        var day=new DateOnly(2026,12,7);
        var prior=Bars(new(2026,12,4),360);
        var current=Bars(day,375);
        var late=Bars(new(2026,12,4),375)[374];
        var history=BelMovementService.PriorSessions([..prior,late,..current],day,calendar);
        Assert.Equal(360,Assert.Single(history).Value.Length);
        Assert.Empty(BelMovementService.PriorSessions(prior.Skip(1),day,calendar));
        Assert.Empty(BelMovementService.PriorSessions([..prior,prior[0]],day,calendar));
        var calc=new BelMarketRegimeCalculator(new(),calendar);
        var end=NseCalendar.Open(day).AddMinutes(375);
        var states=calc.Calculate(end,current,[]);
        var inputs=BelMovementService.Calculate(states,current,prior,[prior,Bars(new(2026,12,3),360)]);
        Assert.Equal(401m,inputs[^1]!.PreviousHigh);
        Assert.Equal(399m,inputs[^1]!.PreviousLow);
        Assert.Equal(1m,inputs[359]!.ClockVolume);
        Assert.Null(inputs[360]!.ClockVolume);
        var prefix=calc.Calculate(end.AddMinutes(-15),current,[]);
        Assert.Equal(360,prefix.Length);
        Assert.Equal(JsonSerializer.Serialize(states[359].Features),JsonSerializer.Serialize(prefix[^1].Features));
        var coverage=ObservationReport.Coverage(new(2026,12,4),end,[..prior.Skip(1),late])
            .Single(x=>x.Symbol=="BEL" && x.Minutes==1);
        Assert.Equal(360,coverage.Expected);
        Assert.Equal(prior[0].StartUtc,Assert.Single(coverage.MissingStartsUtc));
    }

    [Fact]
    public void SplitSessionReferenceAndReplayDoNotCreateBreakMinutes()
    {
        var day=new DateOnly(2024,3,2);
        var calendar=new NseCalendar();
        var grid=HistoricalCandleBackfillService.ExpectedStarts("BEL",CandleInterval.OneMinute,day,day);
        var bars=grid.Select(t=>new MarketCandle("BEL",CandleInterval.OneMinute,t,400,401,399,400,100,true,CandleDataQuality.HistoricalValidated)).ToArray();
        var prior=BelMovementService.PriorSessions(bars,new DateOnly(2024,3,4),calendar);
        Assert.Equal(105,prior[day].Length);
        var states=new BelMarketRegimeCalculator(new(),calendar).Calculate(NseCalendar.Close(day),bars,[]);
        Assert.Equal(grid.Select(t=>t.AddMinutes(1)),states.Select(x=>x.TimestampUtc));
        Assert.All(states.Skip(45),r=>Assert.Equal("SPLIT_WINDOW_REQUIRES_RESET",r.MissingReason));
        Assert.Equal(105,ObservationReport.Coverage(day,NseCalendar.Close(day),bars).Single(r=>r.Symbol=="BEL" && r.Minutes==1).Valid);
        Assert.All(BelMovementService.Calculate(states,bars,null,[]),x=>Assert.Null(x));
    }
}
