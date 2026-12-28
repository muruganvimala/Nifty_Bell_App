using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelMarketRegimeService(IMarketCandleRepository repo,TimeProvider clock,MarketRegimeOptions o,
    BelMarketRegimeCalculator calculator,NseCalendar calendar)
{
    public async Task<BelMarketRegimeResult[]> History(DateTimeOffset? asOfUtc,CancellationToken ct,bool live=false)
    {
        if(!o.Enabled || !(live?o.Live:o.Historical)) return [];
        var cutoff=asOfUtc??(await repo.GetLatestAsync("BEL",CandleInterval.OneMinute,ct))?.EndTimeUtc;
        if(cutoff is not {} at || at.Offset!=TimeSpan.Zero || at>clock.GetUtcNow() || at.Year<2000) return [];
        var day=NseCalendar.Date(at);
        var open=NseCalendar.Open(day);
        if(!calendar.IsTradingDay(day) || at<open.AddMinutes(1)) return [];
        var end=at>NseCalendar.Close(day)?NseCalendar.Close(day):at;
        var bars=await repo.GetAsync("BEL",CandleInterval.OneMinute,open,end.AddMinutes(-1),ct);
        List<MarketCandle> context=[];
        if(end>=open.AddMinutes(5))
            foreach(var symbol in BelMarketRegimeCalculator.Indexes)
                context.AddRange(await repo.GetAsync(symbol,CandleInterval.FiveMinutes,open,end.AddMinutes(-5),ct));
        return calculator.Calculate(at,bars,context);
    }
    public BelMarketRegimeResult Attach(BelMarketRegimeResult row,MicroContext? book,DerivativeView? chain,
        DateTimeOffset received,DateTimeOffset decision)
    {
        bool Valid(DateTimeOffset time)=>time<=decision && decision-time<=TimeSpan.FromSeconds(o.FreshSeconds);
        if(received>decision || received<row.TimestampUtc || !Valid(row.TimestampUtc))
            throw new InvalidOperationException("Stale or future decision.");
        if(book!=null && (!Valid(book.ExchangeTimestampUtc) || book.AvailableAtUtc>decision ||
            book.Flow?.ExchangeTimestampUtc>decision || book.Flow?.ReceivedTimestampUtc>decision || book.Liquidity?.Snapshot.AvailableAtUtc>decision)) book=null;
        if(chain!=null && (!Valid(chain.DecisionUtc) || chain.Futures.Current?.Quote.AvailableAtUtc>decision || chain.Spot?.AvailableAtUtc>decision ||
            chain.Futures.Next?.Quote.AvailableAtUtc>decision ||
            chain.Options.Any(x=>x.Chain.Contracts.Any(c=>c.Quote?.AvailableAtUtc>decision)))) chain=null;
        var availability=new Dictionary<string,bool>(row.Availability);
        availability["OBI"]=book?.Obi5!=null;
        availability["OFI"]=book?.Flow!=null;
        availability["Liquidity"]=book?.Liquidity!=null;
        availability["Futures"]=chain?.Futures.Basis!=null;
        availability["OI"]=chain?.Futures.Current?.Quality.FreshOI==true;
        availability["PCR"]=chain?.Options.Any(x=>x.Positioning.PcrOI!=null)==true;
        availability["IV"]=chain?.Options.Any(x=>x.Volatility.Status=="AVAILABLE")==true;
        List<string> conflicts=[..row.Conflicts],support=[..row.Supporting];
        if(row.Features is {} f)
        {
            if(book?.Obi5*f.R5<0) conflicts.Add("OBI_DIVERGENCE");
            if(book?.Flow?.NormalizedOfi*f.R5>0) support.Add("OFI_CONFIRMS");
            if(chain?.Futures.DivergencePercent*f.R5<0) conflicts.Add("FUTURES_LAG");
            if(book?.Liquidity is {} l) support.Add(l.Classification.ToString());
        }
        return row with { Advanced=new(book,chain),Availability=availability,ReceivedUtc=received,
            AvailableAtUtc=decision,Source="LIVE_OBSERVATION",Supporting=support.ToArray(),Conflicts=conflicts.ToArray(),
            Transitions=row.Transitions.Select(t=>t with {ConfirmedUtc=decision}).ToArray() };
    }
}
