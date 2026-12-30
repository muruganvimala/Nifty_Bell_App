using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelOptionChainAssembler(DerivativeOptions o)
{
    private readonly Dictionary<DateOnly,decimal> centers=[];
    public BelDerivativeInstrument[] Select(BelExpiryInformation master,decimal spot,bool remember=true)
    {
        List<BelDerivativeInstrument> result=[];
        foreach(var day in master.Expiries.Take(o.IncludeNextExpiry?2:1))
        {
            var legs=master.Options.Where(i=>i.ExpiryDate==day).ToArray();
            var strikes=legs.Select(i=>i.StrikePrice!.Value).Distinct().Order().ToArray();
            int center=Array.IndexOf(strikes,strikes.MinBy(s=>Math.Abs(s-spot)));
            if(remember && centers.TryGetValue(day,out var old) && Array.IndexOf(strikes,old) is int last &&
                last>=0 && Math.Abs(center-last)<=o.HysteresisSteps) center=last;
            if(remember) centers[day]=strikes[center];
            var selected=strikes.Skip(Math.Max(0,center-o.StrikeCountEachSide))
                .Take(Math.Min(strikes.Length-1,center+o.StrikeCountEachSide)-Math.Max(0,center-o.StrikeCountEachSide)+1).ToHashSet();
            result.AddRange(legs.Where(i=>selected.Contains(i.StrikePrice!.Value)));
        }
        return result.ToArray();
    }
    public BelGreeks? Eligible(DerivativeQuote q,BelDerivativeQuality quality,DateTimeOffset at)
    {
        if(!o.EnableGreeks || !quality.Liquid || q.Greeks is not {} g) return null;
        ProviderField? Field(ProviderField? x,decimal? min=null,decimal? max=null)=>
            x!=null && !string.IsNullOrWhiteSpace(x.Source) && x.ExchangeTimestampUtc<=x.AvailableAtUtc &&
            x.AvailableAtUtc<=at && (at-x.ExchangeTimestampUtc).TotalSeconds<=o.GreekSeconds &&
            !(x.Value<min || x.Value>max)?x:null;
        return new(g.ImpliedVolatility?.Value>0?Field(g.ImpliedVolatility):null,Field(g.Delta,-1,1),
            Field(g.Gamma,0),Field(g.Theta),Field(g.Vega,0));
    }
    public BelOptionChainSnapshot Build(BelExpiryInformation master,BelDerivativeInstrument[] legs,
        DerivativeTape tape,decimal spot,DateTimeOffset at)
    {
        var day=legs.First().ExpiryDate!.Value;
        var strikes=legs.Select(i=>i.StrikePrice!.Value).Distinct().Order().ToArray();
        var atm=master.Options.Where(i=>i.ExpiryDate==day).Select(i=>i.StrikePrice!.Value).MinBy(x=>Math.Abs(x-spot));
        var options=legs.Select(i=>{
            var q=tape.At(i,at);
            var quality=q==null?null:tape.Quality(q,at);
            var prior=at.AddMinutes(-1);
            var old=tape.Fresh(i,prior);
            var greeks=q==null?null:Eligible(q,quality!,at);
            return new BelOptionSnapshot(i,i.StrikePrice==atm?"ATM":(i.StrikePrice<spot)==(i.OptionType=="CE")?"ITM":"OTM",
                q==null?null:q with{Greeks=greeks},quality,q==null?null:tape.Interest(q,at,
                    old!=null && tape.Quality(old,prior).FreshOI?old:null),greeks);
        }).ToArray();
        var fresh=options.Count(c=>c.Quality?.FreshOI==true && c.Quote?.TradedVolume!=null);
        var expected=master.Options.Where(i=>i.ExpiryDate==day).Select(i=>i.StrikePrice).Distinct().Count()*2;
        return new(day,atm,strikes,options,expected==fresh?"FULL_CHAIN_PCR":"PARTIAL_CHAIN_PCR",expected,fresh);
    }
}

public sealed class BelOptionsPositioningCalculator(DerivativeOptions o)
{
    private static decimal? Ratio(decimal? put,decimal? call)=>call>0?put/call:null;
    private static decimal? Sum(IEnumerable<decimal?> values)
    {
        decimal? total=null;
        foreach(var v in values) { if(v==null) return null; total=(total??0)+v; }
        return total;
    }
    public OptionPositioning Calculate(BelOptionChainSnapshot chain,DerivativeTape tape,DateTimeOffset at)
    {
        OptionSide Side(string side)
        {
            var legs=chain.Contracts.Where(x=>x.Instrument.OptionType==side && x.Quality?.FreshQuote==true).ToArray();
            var valid=legs.Where(x=>x.OI?.OpenInterest!=null).ToArray();
            var total=Sum(valid.Select(x=>(decimal?)x.OI!.OpenInterest));
            var peak=valid.Select(x=>new StrikeMeasure(x.Instrument.StrikePrice!.Value,x.OI!.OpenInterest!.Value)).MaxBy(x=>x.Value);
            var changes=valid.Where(x=>x.OI?.Change!=null)
                .Select(x=>new StrikeMeasure(x.Instrument.StrikePrice!.Value,x.OI!.Change!.Value)).ToArray();
            return new(total,Sum(changes.Select(x=>(decimal?)x.Value)),Sum(legs.Select(x=>(decimal?)x.Quote?.TradedVolume)),
                valid.FirstOrDefault(x=>x.Moneyness=="ATM")?.OI?.OpenInterest,peak,
                changes.Where(x=>x.Value>0).MaxBy(x=>x.Value),changes.Where(x=>x.Value<0).MinBy(x=>x.Value),
                Ratio(peak?.Value,total),peak?.Strike-chain.Atm);
        }
        var calls=Side("CE");var puts=Side("PE");
        PcrChange Compare(int m)
        {
            var time=at.AddMinutes(-m);
            var matched=chain.Contracts.Where(c=>c.Quality?.FreshOI==true && c.Quote?.TradedVolume!=null)
                .Select(c=>(Current:c.Quote!,Old:tape.Fresh(c.Instrument,time)))
                .Where(x=>x.Old?.TradedVolume!=null && tape.Quality(x.Old,time).FreshOI).ToArray();
            decimal? Pcr(bool now,bool volume)
            {
                decimal? Total(string side)=>Sum(matched.Where(x=>x.Current.Instrument.OptionType==side).Select(x=>{
                    var q=now?x.Current:x.Old!;
                    return (decimal?)(volume?q.TradedVolume:q.OpenInterest);
                }));
                return Ratio(Total("PE"),Total("CE"));
            }
            return new(m,time,matched.Select(x=>x.Current.Instrument.InstrumentToken).ToArray(),
                Pcr(true,false)-Pcr(false,false),Pcr(true,true)-Pcr(false,true));
        }
        return new(calls,puts,Ratio(puts.TotalOI,calls.TotalOI),Ratio(puts.Volume,calls.Volume),
            o.Windows.Select(Compare).ToArray(),chain.Coverage);
    }
}

public sealed class BelOptionsChainService(DerivativeOptions o):IBelOptionsChainService
{
    public readonly BelOptionChainAssembler Assembler=new(o);
    private readonly BelOptionsPositioningCalculator calc=new(o);
    public OptionsFeatures[] Calculate(BelExpiryInformation master,DerivativeTape tape,DateTimeOffset at,BelDerivativeInstrument[]? monitored=null)
    {
        if(!o.EnableOptions) return [];
        var current=tape.Price(master.Cash,at);
        // Retain the monitored contract inventory when cash is stale; never label its ATM reference fresh.
        var spot=current??(monitored!=null?tape.At(master.Cash,at)?.LastTradedPrice:null);
        if(spot==null) return [];
        var legs=monitored==null?Assembler.Select(master,spot.Value,false):monitored.Intersect(master.Options).ToArray();
        return legs.GroupBy(i=>i.ExpiryDate).Select(g=>{
            var chain=Assembler.Build(master,g.ToArray(),tape,spot.Value,at) with {SpotFresh=current!=null};
            decimal? Iv(DateOnly? day,decimal strike,string side,int minutes=0)
            {
                var i=legs.FirstOrDefault(x=>x.ExpiryDate==day && x.StrikePrice==strike && x.OptionType==side);
                var t=at.AddMinutes(-minutes);
                if(i==null || tape.Fresh(i,t) is not {} q) return null;
                return Assembler.Eligible(q,tape.Quality(q,t),t)?.ImpliedVolatility?.Value;
            }
            decimal? Pair(DateOnly? day,int minutes)=>(Iv(day,chain.Atm,"CE",minutes)+Iv(day,chain.Atm,"PE",minutes))/2;
            var call=Iv(g.Key,chain.Atm,"CE");var put=Iv(g.Key,chain.Atm,"PE");
            var now=(call+put)/2;var prev=Pair(g.Key,1);
            var next=Pair(master.Expiries.Cast<DateOnly?>().FirstOrDefault(d=>d>g.Key),0);
            var wing=chain.Strikes.FirstOrDefault(k=>k>chain.Atm && chain.Strikes.Contains(2*chain.Atm-k));
            var skew=wing>0?Iv(g.Key,2*chain.Atm-wing,"PE")-Iv(g.Key,wing,"CE"):null;
            Volatility v=new(now==null?"UNAVAILABLE":"AVAILABLE",call,put,now,put-call,now-prev,
                now-2*prev+Pair(g.Key,2),skew,next,next-now);
            decimal? acceleration=0;
            foreach(var i in g) acceleration+=tape.Acceleration(i,at,true);
            return new OptionsFeatures(chain,calc.Calculate(chain,tape,at),v,acceleration);
        }).ToArray();
    }
}
